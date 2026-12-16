using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kratyr.Taming;

// Exercise the actual visual-skip rewrite on this installation's game method.
internal static class PassiveChecks
{
    internal static void Verify(Mono.Cecil.AssemblyDefinition game,Action<bool,string> check)
    {
        var method=game.MainModule.GetType("MonsterAI").Methods.Single(m=>m.Name=="UpdateConsumeItem");
        var codes=typeof(OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public)
            .Select(f=>(OpCode)f.GetValue(null)).ToDictionary(c=>c.Value);
        var module=typeof(MonsterAI).Module;
        var body=method.Body.Instructions.Select(i=>{
            object operand=i.Operand;
            if(operand is Mono.Cecil.FieldReference field && (field.Name=="m_consumeItemEffects" || field.Name=="m_consumeTarget" || field.Name=="m_onConsumedItem"))
                operand=module.ResolveField(field.MetadataToken.ToInt32());
            if(operand is Mono.Cecil.MethodReference call && (call.Name=="RemoveOne" || call.Name=="SetTrigger"))
                operand=module.ResolveMethod(call.MetadataToken.ToInt32());
            return new CodeInstruction(codes[i.OpCode.Value],operand);
        }).ToList();
        System.Collections.Generic.List<CodeInstruction> RiderCode(string name) =>
            game.MainModule.GetType("Player").Methods.Single(m=>m.Name==name).Body.Instructions.Select(i=>{
                object operand=i.Operand;
                if (operand is Mono.Cecil.MethodReference call && (call.Name=="SetDoodadControlls" || call.Name=="IsAttached" || call.Name=="GetDrawStaminaDrain"))
                    operand=module.ResolveMethod(call.MetadataToken.ToInt32());
                return new CodeInstruction(codes[i.OpCode.Value],operand);
            }).ToList();
        var controls=RiderCode("SetControls");
        var rewritten=RideView.Buttons.Transpiler(controls).ToList();
        check(rewritten.Count==controls.Count+2 && rewritten.Count(op=>op.operand is MethodInfo m && m.Name=="Exit")==1,
            "riding filters only the doodad exit condition");
        var bow=RideView.Bow.Transpiler(RiderCode("UpdateAttackBowDraw")).ToList();
        check(bow.Count(op=>op.operand is MethodInfo m && m.Name=="Attached")==1 &&
            bow.Count(op=>op.operand is MethodInfo m && m.Name=="DrawCost")==1,"bow attachment and stamina hooks");
        foreach (string name in new[]{"UpdateGroundTilt","OnCollisionStay"})
		{
			bool tilt=name=="UpdateGroundTilt";
			var source=game.MainModule.GetType("Character").Methods.Single(m=>m.Name==name).Body.Instructions.Select(i=>{
				object operand=i.Operand;
				if (operand is Mono.Cecil.MethodReference call &&
					(call.Name=="InverseTransformVector" || call.Name=="get_radius" || call.Name=="get_center"))
					operand=module.ResolveMethod(call.MetadataToken.ToInt32());
				return new CodeInstruction(codes[i.OpCode.Value],operand);
			}).ToArray();
			var patched=RideFooting.Rewrite(source,tilt).ToArray();
			int Count(string methodName)=>patched.Count(i=>i.operand is MethodInfo m && m.Name==methodName);
			check(Count("Radius")== (tilt ? 2 : 1) && Count("Center")== (tilt ? 0 : 1),"world capsule reads "+name);
			if (tilt) check(Count("LocalNormal")==1 && Count("InverseTransformVector")==1,"unit ground normal, preserve flight velocity");
		}
		var gen=new DynamicMethod("PassiveTest",typeof(void),Type.EmptyTypes).GetILGenerator();
        int visual=body.FindIndex(i=>i.operand is FieldInfo f && f.Name=="m_consumeItemEffects")-1;
        var originalLabel=gen.DefineLabel();
        body[visual].labels.Add(originalLabel);
        var guarded=PassiveAnimals.GuardConsumeEffects(body,gen).ToList();
        check(guarded[visual].labels.Contains(originalLabel) && guarded[visual].opcode==OpCodes.Ldarg_1 &&
            guarded[visual+1].opcode==OpCodes.Brtrue_S && guarded[visual+5].labels.Contains((Label)guarded[visual+1].operand),
            "ordinary native consume effects retained");
        int destination=guarded.FindIndex(i=>i.labels.Contains((Label)guarded[visual+4].operand));
        check(guarded[visual+3].opcode==OpCodes.Isinst && Equals(guarded[visual+3].operand,typeof(PassiveBrain)) &&
            destination>visual+5 && guarded[destination+2].operand is FieldInfo target && target.Name=="m_consumeTarget",
            "non-humanoid passive meal resumes at native target reset");
        check(guarded.Take(visual).Count(i=>i.operand is MethodInfo m && m.Name=="RemoveOne")==1 &&
            guarded.Take(visual).Any(i=>i.operand is FieldInfo f && f.Name=="m_onConsumedItem"),
            "native one-item removal and callback precede visual skip");
        body[visual]=new CodeInstruction(OpCodes.Ldarg_S,(byte)1);
        var normalized=PassiveAnimals.GuardConsumeEffects(body,gen).ToList();
        check(normalized.Count==body.Count+5,"expanded Harmony argument form");
        bool rejected=false;
        try { PassiveAnimals.GuardConsumeEffects(body.Take(visual),gen).ToArray(); }
        catch(InvalidOperationException) { rejected=true; }
        check(rejected,"unknown consume layout rejected");
        using var kt=Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(PassiveBrain).Assembly.Location);
        var tick=kt.MainModule.GetType(typeof(PassiveBrain).FullName).Methods.Single(m=>m.Name=="UpdateAI");
        check(!tick.Body.Instructions.Any(i=>i.OpCode.Code==Mono.Cecil.Cil.Code.Castclass &&
            i.Operand is Mono.Cecil.TypeReference t && t.Name=="Humanoid"),"animal update needs no Humanoid cast");
    }
}
