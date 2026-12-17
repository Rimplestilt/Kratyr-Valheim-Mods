using UnityEngine;

namespace Kratyr.Taming
{
    // Tack meshes have no standable collider. Only provide footing during
    // a voluntary local dismount, never a portal, death or forced release.
    internal sealed class SaddleLanding : MonoBehaviour
    {
        private static SaddleLanding current;
        private GroundMount mount;
        private Player rider;
        private Vector3 start;
        private float halfWidth;

        internal static void Dismount(Player player)
        {
            var m=MountRuntime.Riding(player);
            var feet=Vector3.zero;
            bool land=m?.Fit!=null && m.Body && !m.Body.IsDead() && !player.IsDead() &&
                !player.IsTeleporting() && !m.Body.IsSwimming() && m.Body.IsOnGround() && m.Fit.Landing(player,out feet);
            bool water=m?.Fit!=null && m.Body && m.Body.IsSwimming() && !m.Body.IsDead() &&
                !player.IsDead() && !player.IsTeleporting() && m.Fit.Exit(player,out feet);
            player.StopDoodadControl();
            if(water && !player.IsAttached() && player.GetDoodadController()==null && player.TryGetComponent<Rigidbody>(out var swimming))
            {
                swimming.position=feet;
                player.transform.position=feet;
                swimming.linearVelocity=Vector3.zero;
                return;
            }
            if(!land || player.IsAttached() || player.GetDoodadController()!=null ||
                !player.TryGetComponent<Rigidbody>(out var rb) || !m.Body || m.Fit==null || !m.Fit.Frame) return;

            if(current) current.Clear();
            var pad=new GameObject("KT Saddle footing"){layer=LayerMask.NameToLayer("static_solid")};
            pad.transform.position=feet-Vector3.up*.09f;
            current=pad.AddComponent<SaddleLanding>();
            current.mount=m;
            current.rider=player;
            current.start=m.Fit.Cushion;
            current.halfWidth=Mathf.Clamp(.36f*m.Fit.VisualSize,.36f,.65f);
            var floor=pad.AddComponent<BoxCollider>();
            floor.size=new Vector3(2*current.halfWidth,.12f,2*current.halfWidth);
            foreach(var collider in m.Body.GetComponentsInChildren<Collider>())
                if(collider.enabled && !collider.isTrigger) Physics.IgnoreCollision(floor,collider);
            // Set both poses after native detach so interpolation cannot pull
            // the newly released player back to the old ground exit.
            rb.position=feet;
            player.transform.position=feet;
            rb.linearVelocity=Vector3.zero;
        }

        private void FixedUpdate()
        {
            if(!rider || rider!=Player.m_localPlayer || rider.IsDead() || rider.IsAttached() || rider.IsTeleporting() ||
                !mount.Body || mount.Body.IsDead() || mount.Fit==null || !mount.Fit.Frame || !mount.Fit.Gear ||
                (mount.Fit.Cushion-start).sqrMagnitude>halfWidth*halfWidth)
            { Clear(); return; }
            var delta=rider.transform.position-transform.position;
            if(delta.y<-.1f || delta.y>.32f || Mathf.Abs(delta.x)>halfWidth || Mathf.Abs(delta.z)>halfWidth) Clear();
        }
        private void Clear()
        {
            if(current==this) current=null;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
