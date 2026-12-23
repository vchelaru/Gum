using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using RenderingLibrary.Graphics;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Reflection;

public class TypeManager : ITypeManager
{
    List<Type>? mTypes;
    private readonly ConcurrentDictionary<string, Type?> _resolved = new ConcurrentDictionary<string, Type?>();
    // Bumped whenever the type list changes, so a lookup that scanned the old list doesn't cache.
    private int _generation;

    /// <summary>Runs between a lookup's scan and its caching, so a test can change the type list there.</summary>
    internal Action? AfterResolveForTests { get; set; }

    public void AddType(Type type)
    {
        if (mTypes == null)
        {
            throw new Exception("Must call TypeManager.Initialize first");
        }
        mTypes.Add(type);
        // A name that resolved to nothing, or a nullable of it, may resolve to the new type now.
        Interlocked.Increment(ref _generation);
        _resolved.Clear();
    }

    [RequiresUnreferencedCode("Scans all types in the executing, RenderingLibrary, and GumCommon-linked assemblies via Assembly.GetTypes(), which can be incomplete or throw after trimming.")]
    public void Initialize()
    {
        List<Type> allTypes = new List<Type>();

        allTypes.AddRange(Assembly.GetExecutingAssembly().GetTypes());

        allTypes.AddRange(Assembly.GetAssembly(typeof(VerticalAlignment))!.GetTypes());

        allTypes.AddRange(Assembly.GetAssembly(typeof(DimensionUnitType))!.GetTypes());

        mTypes = allTypes;
        Interlocked.Increment(ref _generation);
        _resolved.Clear();
    }


    [RequiresDynamicCode("Resolving a nullable-enum type name calls Type.MakeGenericType, which requires generating new code at runtime.")]
    public Type? GetTypeFromString(string typeAsString)
    {
        if (mTypes == null)
        {
            throw new Exception("Must call TypeManager.Initialize first");
        }

        if(typeAsString == null)
        {
            throw new ArgumentNullException(nameof(typeAsString));
        }

        typeAsString = VariableSave.GetSimpleTypeName(typeAsString)!;

        // A lookup scans every known type, and project load asks for the same few names once per
        // variable. Concurrent in case a lookup comes from a background thread.
        if (!_resolved.TryGetValue(typeAsString, out Type? type))
        {
            int generation = Volatile.Read(ref _generation);
            type = Resolve(typeAsString);
            AfterResolveForTests?.Invoke();
            if (Volatile.Read(ref _generation) == generation)
            {
                _resolved.TryAdd(typeAsString, type);
                // The list can change between the check and the add; a stale entry must not outlive it.
                if (Volatile.Read(ref _generation) != generation)
                {
                    _resolved.TryRemove(typeAsString, out _);
                }
            }
        }
        return type;
    }

    [RequiresDynamicCode("Resolving a nullable-enum type name calls Type.MakeGenericType, which requires generating new code at runtime.")]
    private Type? Resolve(string typeAsString)
    {
        // GetTypeFromString checked this before asking.
        List<Type> mTypes = this.mTypes!;
        bool isQualified = typeAsString.Contains(".");

        if (isQualified)
        {
            foreach (Type type in mTypes)
            {
                if (type.FullName == typeAsString)
                {
                    return type;
                }
            }
        }
        else
        {
            if (typeAsString == "bool") return typeof(bool);
            if (typeAsString == "bool?") return typeof(bool?);
            if (typeAsString == "float") return typeof(float);
            if (typeAsString == "float?") return typeof(float?);
            if (typeAsString == "int") return typeof(int);
            if (typeAsString == "int?") return typeof(int?);
            if (typeAsString == "double") return typeof(double);
            if (typeAsString == "double?") return typeof(double?);
            if (typeAsString == "decimal") return typeof(decimal);
            if (typeAsString == "decimal?") return typeof(decimal?);
            if (typeAsString == "string") return typeof(string);
            if (typeAsString == "long") return typeof(long);
            if (typeAsString == "long?") return typeof(long?);
            if (typeAsString == "char") return typeof(char);

            if (typeAsString == "List<string>") return typeof(List<string>);
            if (typeAsString == "List<int>") return typeof(List<int>);
            if (typeAsString == "List<double>") return typeof(List<double>);
            if (typeAsString == "List<bool>") return typeof(List<bool>);
            if (typeAsString == "List<float>") return typeof(List<float>);
            if (typeAsString == "List<Vector2>") return typeof(List<System.Numerics.Vector2>);
            if (typeAsString == "List<System.Numerics.Vector2>") return typeof(List<System.Numerics.Vector2>);

            // avoid ambiguity

            // We'd never use the XNA-like blend part of GumCore in the tool:
            if (typeAsString == "Blend") return typeof(Gum.RenderingLibrary.Blend);

            foreach (Type type in mTypes)
            {
                if (type.Name == typeAsString)
                {
                    return type;
                }
            }

            // Custom enum nullables: "Foo?" -> typeof(Nullable<Foo>). Primitive nullables
            // are matched explicitly above; this is the catch-all so FormsProperty entries
            // like Type="Orientation?" or Type="ResizeBehavior?" resolve to a typed
            // PropertyType in the variable grid (giving an enum picker with a None entry)
            // instead of falling back to a string textbox.
            if (typeAsString.Length > 1 && typeAsString[typeAsString.Length - 1] == '?')
            {
                string underlyingName = typeAsString.Substring(0, typeAsString.Length - 1);
                foreach (Type type in mTypes)
                {
                    if (type.IsEnum && type.Name == underlyingName)
                    {
                        return typeof(Nullable<>).MakeGenericType(type);
                    }
                }
            }
        }

        return null;
    }
}
