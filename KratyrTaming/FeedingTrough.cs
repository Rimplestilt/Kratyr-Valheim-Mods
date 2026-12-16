using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
    internal sealed class FeedingTrough : MonoBehaviour
    {
        internal const int Columns=4, Rows=2, Wood=12;
        // Scale the visual children and physical dimensions, never the networked chest root.
        internal const float ScaleFactor=.8f, HalfLength=ScaleFactor, HalfWidth=.49f*ScaleFactor;
        private const string Prefab="KT_FeedingTrough", Name="Kratyr Feeding Trough", Request="KT_TroughAccess1";
        private static readonly HashSet<FeedingTrough> loaded=new();
        private sealed class Search { internal FeedingTrough Target; internal Vector3 Approach; internal float Until; }
        private static readonly ConditionalWeakTable<MonsterAI,Search> searches=new();
        private static readonly Func<Container,bool> reload=AccessTools.MethodDelegate<Func<Container,bool>>(AccessTools.Method(typeof(Container),"Load"));
        private static readonly Func<MonsterAI,ItemDrop.ItemData,bool> accepts=AccessTools.MethodDelegate<Func<MonsterAI,ItemDrop.ItemData,bool>>(AccessTools.Method(typeof(MonsterAI),"CanConsume"));
        private static readonly Func<BaseAI,float,Vector3,float,bool,bool> walk=AccessTools.MethodDelegate<Func<BaseAI,float,Vector3,float,bool,bool>>(AccessTools.Method(typeof(BaseAI),"MoveTo"));
        private static readonly Func<BaseAI,Vector3,bool> reachable=AccessTools.MethodDelegate<Func<BaseAI,Vector3,bool>>(AccessTools.Method(typeof(BaseAI),"HavePath"));
        private static readonly int walls=LayerMask.GetMask("piece","Default","terrain","static_solid");
        private Container chest;
        private ZNetView view;
        private float nextRequest;

        internal static void Install()
        {
            if (!Plugin.Passive) PrefabManager.OnVanillaPrefabsAvailable+=Register;
            new Terminal.ConsoleCommand("kt_trough","Check Kratyr Feeding Trough in your hammer menu",args =>
            {
                string status=MenuStatus();
                args.Context.AddString(status);
                Plugin.Log.LogInfo(status);
            });
            new Terminal.ConsoleCommand("kt_troughs","Host: list saved Cartur trough locations and contents", args =>
            {
                void Print(string line) { args.Context.AddString(line); Plugin.Log.LogInfo(line); }
                if (!ZNet.instance || !ZNet.instance.IsServer() || !ZNetScene.instance || ZDOMan.instance==null)
                { Print("Host world required."); return; }
                int hash="piece_cartur_trough".GetStableHashCode(), count=0, full=0, unread=0;
                foreach (var d in CargoRecovery.Records(ZDOMan.instance).Values)
                {
                    if (d.GetPrefab()!=hash) continue;
                    count++;
                    string contents="empty";
                    var bytes=d.GetByteArray(ZDOVars.s_items);
                    if (bytes!=null && bytes.Length>0)
                    {
                        if (!MigrationPreview.InventoryItems(bytes,out var items)) { unread++; contents="unreadable - check in game"; }
                        else if (items.Count>0)
                        {
                            full++;
                            contents=string.Join(", ",items.Select(i=>(ZNetScene.instance.GetPrefab(i.prefab)?.name ?? "unknown")+" x"+i.item.m_stack));
                        }
                    }
                    Print($"Cartur trough {d.GetPosition()} (x,y,z) {contents}");
                }
                Print($"This world has {count} Cartur troughs, {full} stocked, {unread} unreadable. Check loose bait separately. Empty and dismantle all before removal.");
            });
        }
        internal static void Uninstall() => PrefabManager.OnVanillaPrefabsAvailable-=Register;

        private static string MenuStatus()
        {
            const string label=Name+": ";
            if (Plugin.Passive) return label+"catalog mode. Another taming provider is loaded.";
            var player=Player.m_localPlayer;
            if (!player || !ZNetScene.instance || !ObjectDB.instance) return label+"enter a world first.";
            var root=ZNetScene.instance.GetPrefab(Prefab);
            if (!root || !root.TryGetComponent<Piece>(out var piece)) return label+"piece prefab missing.";
            var hammer=ObjectDB.instance.GetItemPrefab("Hammer");
            var table=hammer ? hammer.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_buildPieces : null;
            if (!table || !table.m_pieces.Contains(root)) return label+"missing from the hammer piece table.";
            string available=player.GetBuildTool()==table
                ? (table.m_availablePieces.Contains(piece) ? "yes" : "no")
                : "equip the standard hammer and retry";
            return label+$"enabled={piece.m_enabled}, category={piece.m_category}, tags={piece.m_usage}, "+
                $"discovery requirements met={player.HaveRequirements(piece,Player.RequirementMode.IsKnown)}, listed={available}.";
        }

        // The usage-based hammer reads m_usage independently of the legacy category.
        // If left unset, the chest clone can remain tagged only as storage.
        internal static PieceConfig Recipe() => new PieceConfig {
            Name=Name, Description="Hungry creatures eat suitable food from this open trough. Close it to allow feeding.",
            PieceTable=PieceTables.Hammer, Category="Misc",
            Usage=new[]{PieceUsages.Misc, PieceUsages.Storage, PieceUsages.Furniture},
            Requirements=new[]{new RequirementConfig("Wood",Wood,0,true)}
        };

        private static void Register()
        {
            Uninstall();
            try
            {
                var piece=new CustomPiece(Prefab,"piece_chest_wood",Recipe());
                var root=piece.PiecePrefab;
                var box=root.GetComponent<Container>();
                box.m_name=Name;
                box.m_width=Columns;
                box.m_height=Rows;
                box.m_open=box.m_closed=null;
                box.m_autoDestroyEmpty=false;
                root.GetComponent<Piece>().m_craftingStation=null;
                // The first renderer on both the floor and chest is the displaced
                // snow overlay. Select the opaque chest itself, never the overlay.
                var wood=root.GetComponentsInChildren<MeshRenderer>(true)
                    .Select(r=>r.sharedMaterial).FirstOrDefault(m=>m && TroughArt.IsWood(m.name));
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled=false;
                foreach (var c in root.GetComponentsInChildren<Collider>(true)) c.enabled=false;
                root.layer=LayerMask.NameToLayer("piece");
                var bounds=root.AddComponent<BoxCollider>();
                // Align the contact plane with the bottom of the two wooden feet.
                bounds.size=new Vector3(2*HalfLength,.55f*ScaleFactor,2*HalfWidth);
                bounds.center=Vector3.up*(bounds.size.y*.5f);
                try { TroughArt.Attach(root,wood); }
                catch (Exception error)
                {
                    Plugin.Log.LogWarning("Trough artwork unavailable, using basic boards: "+error);
                    FallbackBoards(root,wood);
                }
                root.AddComponent<FeedingTrough>();
                if (!PieceManager.Instance.AddPiece(piece)) throw new InvalidOperationException("Piece registration was rejected.");
            }
            catch (Exception e) { Plugin.Log.LogError("Trough registration failed: "+e); }
        }

        private static void FallbackBoards(GameObject root,Material wood)
        {
            void Board(float x,float y,float z,float w,float h,float depth)
            {
                var plank=GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyImmediate(plank.GetComponent<Collider>());
                plank.name="Board";
                plank.layer=root.layer;
                plank.transform.SetParent(root.transform,false);
                plank.transform.localPosition=new Vector3(x,y,z)*ScaleFactor;
                plank.transform.localScale=new Vector3(w,h,depth)*ScaleFactor;
                if (wood) plank.GetComponent<MeshRenderer>().sharedMaterial=wood;
            }
            Board(0,.19f,0,1.94f,.1f,.78f);
            foreach (int side in new[]{-1,1})
            {
                Board(side*.77f,.08f,0,.15f,.16f,.87f);
                Board(side*.93f,.47f,0,.1f,.46f,.66f);
                for (int row=0;row<2;row++) Board(0,.35f+row*.23f,side*.38f,1.96f,.22f,.1f);
                foreach (int end in new[]{-1,1}) Board(end*.92f,.42f,side*.435f,.12f,.6f,.065f);
            }
        }

        private Inventory watched;
        private TroughFoodDisplay display;
        private void Start()
        {
            view=GetComponent<ZNetView>();
            chest=GetComponent<Container>();
            if (!view || !view.IsValid() || !chest || Plugin.Passive) return;
            view.Register<ZDOID>(Request,Transfer);
            loaded.Add(this);
            try
            {
                watched=chest.GetInventory();
                if (watched==null) return;
                display=TroughArt.Display(transform);
                if (display==null) return;
                watched.m_onChanged+=RefreshFood;
                RefreshFood();
            }
            catch (Exception error) { DisableDisplay(error); }
        }
        private void RefreshFood()
        {
            // A visual failure must never interrupt an inventory save or a feeding transaction.
            try { display?.Show(watched); }
            catch (Exception error) { DisableDisplay(error); }
        }
        private void DisableDisplay(Exception error=null)
        {
            if (watched!=null && display!=null) watched.m_onChanged-=RefreshFood;
            display?.Dispose();
            display=null;
            watched=null;
            if (error!=null) Plugin.Log.LogWarning("Trough display disabled: "+error);
        }
        private void OnDestroy()
        {
            loaded.Remove(this);
            DisableDisplay();
        }

        private bool Closed => isActiveAndEnabled && view && view.IsValid() && chest &&
            !chest.IsInUse() && view.GetZDO().GetInt(ZDOVars.s_inUse)==0;

        private static bool Hungry(MonsterAI ai,out ZDO animal)
        {
            animal=ai.GetComponent<ZNetView>()?.GetZDO();
            var tame=CreatureSetup.AiTame(ai);
            if (animal==null || !tame || !tame.IsHungry() || ai.IsAlerted() || ai.IsSleeping() ||
                ai.m_onConsumedItem==null || ai.m_consumeItems==null || ai.m_consumeItems.Count==0 ||
                animal.GetLong(ZDOVars.s_user)!=0 || animal.GetLong(CreatureState.Summon)!=0 ||
                animal.GetInt(CreatureState.StaffLimit)>0 || !string.IsNullOrEmpty(animal.GetString(CreatureState.SlsSummoned)) ||
                tame.m_startsTamed || tame.m_unsummonDistance>0 || tame.m_unsummonOnOwnerLogoutSeconds>0) return false;
            if (CreatureSetup.TryGet(ai,out var s) && s.BlockReason(animal)!=null) return false;
            var body=ai.GetComponent<Character>();
            return body && !body.IsDead() && !body.m_boss && !body.InAttack();
        }

        private ItemDrop.ItemData Meal(MonsterAI ai)
        {
            reload(chest);
            foreach (var item in chest.GetInventory().GetAllItems())
                if (item.m_stack>0 && item.m_dropPrefab && accepts(ai,item) &&
                    (!CreatureSetup.TryGet(ai,out var s) || s.Accepts(item,s.Tamed))) return item;
            return null;
        }
        private bool InReach(Character body,float reach) =>
            (body.transform.position-transform.position).sqrMagnitude<=reach*reach &&
            !Physics.Linecast(body.GetCenterPoint(),transform.position+Vector3.up*(.83f*ScaleFactor),walls,QueryTriggerInteraction.Ignore);
        // Leave room for the animal at the ends and corners of the bowl.
        private static float Reach(MonsterAI ai, Character body) => Mathf.Max(ai.m_consumeRange,body.GetRadius()+1.5f*ScaleFactor);

        private Vector3 ApproachPoint(Vector3 from, float radius)
        {
            var local=transform.InverseTransformPoint(from);
            var edge=new Vector3(Mathf.Clamp(local.x,-HalfLength,HalfLength),0f,Mathf.Clamp(local.z,-HalfWidth,HalfWidth));
            local.y=0f;
            var outward=(local-edge).normalized;
            return transform.TransformPoint(edge+outward*(radius+.08f));
        }

        // As with native chest opening, move ownership first. Only the peer owning
        // both records may debit a stack and run the normal feeding callback.
        private void Transfer(long sender,ZDOID id)
        {
            if (!Plugin.Ready || !Closed || !view.IsOwner()) return;
            var obj=ZNetScene.instance.FindInstance(id);
            var ai=obj ? obj.GetComponent<MonsterAI>() : null;
            if (!ai || !Hungry(ai,out var animal) || animal.GetOwner()!=sender) return;
            var body=obj.GetComponent<Character>();
            if (!InReach(body,Reach(ai,body)) || Meal(ai)==null) return;
            var data=view.GetZDO();
            ZDOMan.instance.ForceSendZDO(sender,data.m_uid);
            data.SetOwner(sender);
        }

        internal static bool TryFeed(MonsterAI ai,float dt,bool scan)
        {
            if (loaded.Count==0 || ai.m_consumeItems==null || ai.m_consumeItems.Count==0) return false;
            searches.TryGetValue(ai,out var state);
            if (!scan && (state==null || !state.Target)) return false;
            if (!Hungry(ai,out var animal) || !animal.IsOwner())
            {
                if (state!=null) state.Target=null;
                return false;
            }
            var pos=ai.transform.position;
            float range=Mathf.Min(12f,ai.m_consumeSearchRange);
            if (scan)
            {
                FeedingTrough best=null;
                float nearest=range*range;
                var bestApproach=pos;
                var creature=ai.GetComponent<Character>();
                float limit=Reach(ai,creature);
                foreach (var candidate in loaded)
                {
                    float d=(candidate.transform.position-pos).sqrMagnitude;
                    if (d>nearest || !candidate.Closed || candidate.Meal(ai)==null) continue;
                    var approach=candidate.ApproachPoint(pos,creature.GetRadius());
                    if (d<=limit*limit)
                    {
                        if (!candidate.InReach(creature,limit)) continue;
                    }
                    else if (!reachable(ai,approach)) continue;
                    bestApproach=approach;
                    nearest=d;
                    best=candidate;
                }
                if (state==null && !best) return false;
                state ??= searches.GetValue(ai, _=>new Search());
                state.Target=best;
                state.Approach=bestApproach;
                state.Until=Time.time+Mathf.Min(8f,ai.m_consumeSearchInterval*.8f);
            }
            var target=state.Target;
            if (!target || !target.Closed || Time.time>state.Until || (target.transform.position-pos).sqrMagnitude>range*range)
            { state.Target=null; return false; }
            var body=ai.GetComponent<Character>();
            float reach=Reach(ai,body);
            if ((pos-target.transform.position).sqrMagnitude>reach*reach)
            {
                walk(ai,dt,state.Approach,.15f,false);
                return true;
            }
            if (!target.InReach(body,reach)) { state.Target=null; return false; }
            if (!target.view.IsOwner())
            {
                if (Time.time>=target.nextRequest)
                {
                    target.nextRequest=Time.time+2f;
                    target.view.InvokeRPC(Request,animal.m_uid);
                }
                return true;
            }
            state.Target=null;
            var item=target.Meal(ai);
            var template=item?.m_dropPrefab.GetComponent<ItemDrop>();
            if (!template) return false;
            var inventory=target.chest.GetInventory();
            var saved=item.Clone();
            saved.m_stack=1;
            long before=animal.GetLong(ZDOVars.s_tameLastFeeding);
            if (!inventory.RemoveItem(item,1)) return false;
            try { ai.m_onConsumedItem(template); }
            catch (Exception e) { Plugin.Log.LogError("Trough feeding failed: "+e); }
            if (animal.GetLong(ZDOVars.s_tameLastFeeding)==before)
            {
                if (!inventory.AddItem(saved)) ItemDrop.DropItem(saved,1,target.transform.position+Vector3.up,Quaternion.identity);
                return false;
            }
            ai.StopMoving();
            return true;
        }
    }
}
