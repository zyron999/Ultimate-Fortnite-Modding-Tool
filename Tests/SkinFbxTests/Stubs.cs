using System;
using System.IO;

namespace Microsoft.UI.Xaml
{
    public enum Visibility
    {
        Visible,
        Collapsed
    }
}

namespace UFMT.Core
{
    internal static class TemplateLoader
    {
        public static string Root = "";
        internal static byte[] GetEmbeddedFile(string Version, string filePath, string fullFileName)
        {
            string v = Version.Replace(".", "_").Replace("-", "_");
            string path = Path.Combine(Root, v, fullFileName);
            if (!File.Exists(path)) { Log.Error($"{path} not found"); return null; }
            return File.ReadAllBytes(path);
        }
    }

    internal static class Log
    {
        public static void Error(string msg) { Console.WriteLine("[ERR] " + msg); }
        public static void Success(string msg) { Console.WriteLine("[OK] " + msg); }
    }
}
