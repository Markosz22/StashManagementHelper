#nullable enable
using System;
using System.Reflection;
using HarmonyLib;

namespace StashManagementHelper.Patches;

internal static class PatchTarget
{
    internal static MethodInfo Require(Type owner, string name, Type result, params Type[] parameters)
    {
        var method = AccessTools.DeclaredMethod(owner, name, parameters);
        if (method == null || method.ReturnType != result)
            throw new MissingMethodException(owner.FullName, name);
        var actual = method.GetParameters();
        if (actual.Length != parameters.Length) throw new MissingMethodException(owner.FullName, name);
        for (int i = 0; i < parameters.Length; i++)
            if (actual[i].ParameterType != parameters[i]) throw new MissingMethodException(owner.FullName, name);
        return method;
    }
}
