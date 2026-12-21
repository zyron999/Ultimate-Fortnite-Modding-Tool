using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UFMT.Core
{
    internal static class Log
    {
        internal static void Error(string message)
        {
            Console.ForegroundColor = ConsoleColor.DarkRed;
            Console.WriteLine($"[ERR] {message}");
            Console.ForegroundColor = ConsoleColor.White;
        }

        internal static void Success(string message)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[OK] {message}");
            Console.ForegroundColor = ConsoleColor.White;
        }

        internal static void Warning(string message)
        {
            Console.ForegroundColor = ConsoleColor.DarkYellow;
            Console.WriteLine($"[WRN] {message}");
            Console.ForegroundColor = ConsoleColor.White;
        }

        internal static void Test(string message)
        {
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine($"[TEST] {message}");
            Console.ForegroundColor = ConsoleColor.White;
        }
    }
}
