using System;
using System.IO;
using System.Reflection;
class NativeRuntimeLoadProbe
{
    static int Main(string[] args)
    {
        try
        {
            AppDomain.CurrentDomain.AssemblyResolve+=(sender,eventArgs)=>{
                string name=new AssemblyName(eventArgs.Name).Name+".dll";
                foreach(string folder in args)
                {string path=Path.Combine(folder,name);if(File.Exists(path))return Assembly.LoadFrom(path);}
                return null;
            };
            foreach(string file in Directory.GetFiles(args[0],"*.dll"))
            {
                var assembly=Assembly.LoadFrom(file);
                foreach(var reference in assembly.GetReferencedAssemblies())
                    if(reference.Name.StartsWith("UnityEditor"))throw new Exception("Editor dependency in "+file);
                Console.WriteLine("PLAYER_TYPE_LOAD_PASS "+Path.GetFileName(file)+" types="+assembly.GetTypes().Length);
            }
            return 0;
        }
        catch(ReflectionTypeLoadException error)
        {foreach(var item in error.LoaderExceptions)Console.WriteLine(item);return 1;}
        catch(Exception error){Console.WriteLine(error);return 1;}
    }
}
