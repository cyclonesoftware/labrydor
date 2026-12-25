using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Razor.Hosting;

namespace Labrydor.Hosting.Tests;

/// <summary>
/// A module in its own generated assembly, described the way the Razor compiler describes one that contains
/// <c>.cshtml</c> files at the given paths. It saves a library project for each combination of files.
/// </summary>
public abstract class EmittedModule(string id) : LabrydorHostModule
{
    public override string Id => id;

    public static LabrydorHostModule Create(string id, params string[] viewPaths)
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Emitted." + id), AssemblyBuilderAccess.Run);
        ModuleBuilder types = assembly.DefineDynamicModule("Emitted");

        AddAttribute<ProvideApplicationPartFactoryAttribute>(
            assembly, [typeof(string)], "Microsoft.AspNetCore.Mvc.ApplicationParts.ConsolidatedAssemblyApplicationPartFactory, Microsoft.AspNetCore.Mvc.Razor");
        for (int index = 0; index < viewPaths.Length; index++)
        {
            Type view = types.DefineType($"View{index}", TypeAttributes.Public, typeof(EmittedView)).CreateType();
            AddAttribute<RazorCompiledItemAttribute>(
                assembly, [typeof(Type), typeof(string), typeof(string)], view.FullName!, "mvc.1.0.view", viewPaths[index]);
        }

        TypeBuilder module = types.DefineType("Module", TypeAttributes.Public, typeof(EmittedModule));
        ConstructorInfo baseConstructor = typeof(EmittedModule)
            .GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(string)])!;
        ILGenerator constructor = module
            .DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(string)])
            .GetILGenerator();
        constructor.Emit(OpCodes.Ldarg_0);
        constructor.Emit(OpCodes.Ldarg_1);
        constructor.Emit(OpCodes.Call, baseConstructor);
        constructor.Emit(OpCodes.Ret);

        return (LabrydorHostModule)Activator.CreateInstance(module.CreateType(), id)!;
    }

    // Written by hand because CustomAttributeBuilder adds the assembly name to a type in the same assembly. The compiler
    // does not, and a generated assembly cannot be loaded by name.
    private static void AddAttribute<TAttribute>(AssemblyBuilder assembly, Type[] argumentTypes, params string[] arguments)
    {
        using MemoryStream value = new();
        using BinaryWriter writer = new(value, Encoding.UTF8);
        writer.Write((ushort)1);
        foreach (string argument in arguments)
        {
            // The attribute format's length prefix is the same as BinaryWriter's below 128 bytes.
            Assert.InRange(Encoding.UTF8.GetByteCount(argument), 0, 127);
            writer.Write(argument);
        }

        writer.Write((ushort)0);
        writer.Flush();

        assembly.SetCustomAttribute(typeof(TAttribute).GetConstructor(argumentTypes)!, value.ToArray());
    }
}

public abstract class EmittedView : RazorPage<object?>
{
    public override Task ExecuteAsync() => Task.CompletedTask;
}
