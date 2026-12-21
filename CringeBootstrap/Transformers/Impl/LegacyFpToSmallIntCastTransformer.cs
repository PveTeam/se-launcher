using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using dnlib.DotNet;
using SharedCringe.Abstractions.Transformers;

namespace CringeBootstrap.Transformers.Impl;

internal class LegacyFpToSmallIntCastTransformer : ITransformer
{
    public ImmutableArray<AssemblyName> AcceptedAssemblies { get; } =
    [
        new("HavokWrapper, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("Sandbox.Common, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("Sandbox.Game, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("Sandbox.Graphics, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("SpaceEngineers.Game, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("SpaceEngineers.ObjectBuilders, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Dedicated, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Audio, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.EOS, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Steam, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Game, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Input, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Library, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Math, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Mod.Io, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Network, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Platform.Windows, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Render, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Render11, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.Scripting, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
        new("VRage.UserInterface, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"),
    ];
    
    public bool Transform(TransformationContext context)
    {
        var assembly = context.Module.Assembly;
        if (assembly.CustomAttributes.IsDefined(typeof(LegacyFpToSmallIntCastAttribute).FullName))
            return false;

        var ctor = (IMethodDefOrRef)context.Module.Import(
            typeof(LegacyFpToSmallIntCastAttribute).GetConstructor(BindingFlags.Public | BindingFlags.Instance,
                []));
        assembly.CustomAttributes.Add(new(ctor));
        
        return true;
    }
}
