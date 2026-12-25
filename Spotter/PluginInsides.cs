using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Spotter;

/// <summary>Reading what other plugins offer no call for.</summary>
public static class PluginInsides
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// Finding a property takes longer than reading it, and the same few are read again and again. This does not keep a
    /// plugin from being unloaded: what belongs to a type goes away with it.
    /// </summary>
    private static readonly ConditionalWeakTable<Type, ConcurrentDictionary<string, PropertyInfo?>> Known = new();

    /// <summary>The services of a sync plugin that is loaded, or null. Lightless keeps its host one level deeper.</summary>
    public static IServiceProvider? Services(string pluginName, out Assembly? assembly)
    {
        assembly = null;
        if (LoadedPlugins.Find(pluginName) is not { } plugin)
            return null;

        assembly = plugin.GetType().Assembly;
        var host = Field(plugin, "_host") ?? (Field(plugin, "_lifecycle") is { } lifecycle ? Field(lifecycle, "_host") : null);
        return host == null ? null : Read(host, "Services") as IServiceProvider;
    }

    /// <summary>A public property, or null when there is none of that name.</summary>
    public static object? Read(object from, string property)
        => Known.GetOrCreateValue(from.GetType())
            .GetOrAdd(property, static (name, type) => type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public), from.GetType())
            ?.GetValue(from);

    public static object? Field(object from, string field) => from.GetType().GetField(field, Any)?.GetValue(from);

    public static bool HasField(Type type, string field) => type.GetField(field, Any) != null;

    public static string Reason(Exception ex) => (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).Message;
}
