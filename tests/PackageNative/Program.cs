using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

internal static class Program
{
    private static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 == args.Length) throw new ArgumentException("Missing " + name);
        return args[index + 1];
    }

    private static string Hash(Stream stream)
    {
        using (stream)
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    private static int Main(string[] args)
    {
        try
        {
            int checks = 0;
            void Check(bool condition, string name)
            {
                checks++;
                if (!condition) throw new InvalidOperationException(name);
            }
            string path = Path.GetFullPath(Argument("-cameraPackage"));
            string repo = Argument("-cameraRepo");
            var assembly = Assembly.LoadFrom(path);
            Check(string.Equals(Path.GetFullPath(assembly.Location), path, StringComparison.OrdinalIgnoreCase),
                "Must load the requested merged package, not the unmerged build");
            Type[] types = assembly.GetTypes();
            Check(types.Length > 0, "All package types resolve in the isolated Unity host");
            Check(types.Select(t => t.FullName).Distinct().Count() == types.Length, "No duplicate type names");
            var plugin = assembly.GetType("ChroMapper_CameraMovement.Plugin", true);
            Check(plugin.GetCustomAttributesData().Any(a => a.AttributeType.Name == "PluginAttribute"), "Plugin discovery attribute");
            foreach (string name in new[] { "Init", "Exit" })
            {
                var method = plugin.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
                Check(method != null && method.GetCustomAttributesData().Any(a => a.AttributeType.Name == name + "Attribute"),
                    name + " entry attribute");
            }
            Check(Activator.CreateInstance(plugin) != null, "Plugin constructor loads without invoking Init");
            Check(types.Any(t => t.Namespace == "ScriptMapper.Core"), "Core types are merged");
            Check(assembly.GetType("UniGLTF.RuntimeGltfInstance", true) != null, "UniGLTF is merged");
            Check(assembly.GetType("VRM.VRMSpringBone", true) != null, "VRM is merged");
            string[] resources = assembly.GetManifestResourceNames();
            foreach (string file in new[] { "Icon.png", "vrmavatar.shaders", "commandpreview.shaders" })
            {
                string resource = "ChroMapper_CameraMovement.Resources." + file;
                Check(resources.Contains(resource), "Resource name " + file);
                Check(Hash(assembly.GetManifestResourceStream(resource)) ==
                    Hash(File.OpenRead(Path.Combine(repo, "ChroMapper-CameraMovement/Resources", file))),
                    "Resource content " + file);
            }
            Check(resources.Length == 5 && resources.Contains("ILRepack.List") &&
                resources.Contains("ScriptMapper.Core.Resources.shake_data.json"), "Merged resource set");
            string[] embedded = Directory.GetFiles(Path.Combine(repo, "ChroMapper-CameraMovement/DLL"), "*.dll")
                .Select(Path.GetFileNameWithoutExtension).Concat(new[] { "ScriptMapper.Core" }).ToArray();
            Check(!assembly.GetReferencedAssemblies().Any(a => embedded.Contains(a.Name)), "No external merged dependency references");
            Check(!AppDomain.CurrentDomain.GetAssemblies().Any(a => embedded.Contains(a.GetName().Name)), "No fallback to standalone merged dependencies");
            Console.WriteLine("PASS package native checks=" + checks + "; types=" + types.Length);
            return 0;
        }
        catch (ReflectionTypeLoadException e)
        {
            Console.WriteLine(e);
            foreach (var loader in e.LoaderExceptions) Console.WriteLine(loader);
            return 1;
        }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }
}
