using System;
using System.Linq;
using Mono.Cecil;

public static class ListPlayerMethods
{
    public static void Main(string[] args)
    {
        string path = args[0];
        string wanted = args.Length > 1 ? args[1] : "Player";
        AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(path);
        foreach (TypeDefinition type in asm.MainModule.Types)
        {
            if (type.Name != wanted)
            {
                continue;
            }
            Console.WriteLine("TYPE " + type.FullName + " : " + type.BaseType);
            foreach (MethodDefinition m in type.Methods.OrderBy(x => x.Name))
            {
                Console.WriteLine("  " + (m.IsPublic ? "public " : m.IsPrivate ? "private " : "protected ")
                    + (m.IsVirtual ? "virtual " : "") + m.ReturnType.Name + " " + m.Name + "("
                    + string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name + " " + p.Name).ToArray()) + ")");
            }
        }
    }
}
