using System;
using System.Collections;
using System.Reflection;
using Dalamud.Plugin;

namespace Spotter;

/// <summary>Gets hold of another plugin. Dalamud offers no call for that, so this looks inside it.</summary>
public static class LoadedPlugins
{
    /// <summary>The plugin itself, or null while it is not loaded.</summary>
    /// <param name="internalName">The name of its dll, which can differ from the one it shows.</param>
    public static object? Find(string internalName)
    {
        var dalamud = typeof(IDalamudPlugin).Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager", true)!;
        var manager = dalamud.GetType("Dalamud.Service`1", true)!.MakeGenericType(managerType)
            .GetMethod("Get", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)?.Invoke(null, null);
        if (manager == null || managerType.GetProperty("InstalledPlugins")?.GetValue(manager) is not IEnumerable installed)
            throw new MissingMemberException("Dalamud's list of plugins was not found.");

        foreach (var plugin in installed)
            if (plugin.GetType().GetProperty("InternalName")?.GetValue(plugin) as string == internalName && Instance(plugin) is { } instance)
                return instance;
        return null;
    }

    private static object? Instance(object plugin)
    {
        // A dev plugin is a type of its own, and the field is in the one it is made from.
        for (var type = plugin.GetType(); type != null; type = type.BaseType)
            if (type.GetField("instance", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } field)
                return field.GetValue(plugin);
        throw new MissingFieldException("What Dalamud keeps about a plugin has changed.");
    }
}
