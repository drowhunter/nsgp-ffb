using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NsgpWheel {
[HarmonyPatch(typeof(FollowCam), "DoUpdate")]
internal static class ReverseCamera {
    static readonly AccessTools.FieldRef<FollowCam,CamConfig> Active =
        AccessTools.FieldRefAccess<FollowCam,CamConfig>("active");

    // Replace the chase position before the independent right-stick look-around branch.
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) {
        var code = instructions.ToList();
        var field = AccessTools.Field(typeof(FollowCam), "trailCameraPosition");
        int store = code.FindIndex(i => i.StoresField(field));
        var add = AccessTools.Method(typeof(Vector3), "op_Addition", new[]{typeof(Vector3),typeof(Vector3)});
        if (store < 12 || !code[store-4].Calls(add) || !code[store-5].IsLdloc())
            throw new InvalidOperationException("Unsupported follow-camera trail anchor");
        int divide = code.FindLastIndex(store, store, i => i.opcode == OpCodes.Div);
        if (divide < 2 || store-divide > 16 || !code[divide-2].IsLdloc())
            throw new InvalidOperationException("Unsupported follow-camera trail distance");
        code.InsertRange(store, new[]{
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(code[store-5].opcode, code[store-5].operand),
            new CodeInstruction(code[divide-2].opcode, code[divide-2].operand),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ReverseCamera), nameof(Position)))
        });
        return code;
    }

    static Vector3 Position(Vector3 stock, FollowCam camera, Vector3 anchor, float distance) {
        if (Plugin.P.Profile.AutoReverseCamera.Value) return stock;
        var context = camera.racingContext;
        if (!context || !Plugin.P.OwnCar(context.Control) || Active(camera).fixedYaw || distance <= 0)
            return stock;
        var vehicle = context.vehicle;
        bool reverseSelected = Plugin.P.Mode == Mode.Wheel && Plugin.P.Car == context.Control && Plugin.P.Direction < 0;
        if (!reverseSelected && (!vehicle.rigid || Vector3.Dot(vehicle.rigid.velocity, vehicle.transform.forward) >= -0.1f))
            return stock;
        var heading = Vector3.ProjectOnPlane(camera.targetProxy.forward, Vector3.up);
        return heading.sqrMagnitude < 0.0001f ? stock : anchor - heading.normalized * distance;
    }
}
}

