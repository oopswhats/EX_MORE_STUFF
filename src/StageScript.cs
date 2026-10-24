using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ExMoreStuff
{
    // A stage's Lua scripts run without the game, for the stage pictures drawn from the files (StageRender). The game
    // compiles them with Lua 5.1, 4-byte numbers (floats); <code>_SetupObj.lua places the stage's objects, and
    // <code>_SetupParam.lua sets its lights, fog and colour filter. The scripts only call the game's libraries (Object,
    // Setup, Light, Sound, Effect ...), loop over their own tables and build names: no functions of their own, so this
    // is a small Lua with tables, loops and calls into `host` (library.function, its arguments; what it gives back).
    // Anything else the game would do (a call into a library this doesn't know, a missing value) gives nil and the
    // script runs on.
    class StageScript
    {
        public sealed class Table : Dictionary<object, object>
        {
            public int Length { get { int n = 0; while (ContainsKey((double)(n + 1))) n++; return n; } }
        }

        // a global the scripts didn't set: one of the game's libraries
        sealed class Library { public string Name; }

        sealed class HostFunction { public string Name; }

        class Function
        {
            public uint[] Code;
            public object[] Constants;
        }

        readonly Function main;
        readonly Func<string, object[], object> host;
        readonly Dictionary<string, object> globals = new Dictionary<string, object>();

        public StageScript(byte[] chunk, Func<string, object[], object> host)
        {
            this.host = host;
            if (chunk.Length < 12 || Encoding.ASCII.GetString(chunk, 1, 4) != "LuaQ") throw new FormatException("not a Lua 5.1 script");
            if (chunk[8] != 4 || chunk[10] != 4) throw new FormatException("not the game's Lua (4-byte sizes and numbers)");
            int at = 12;
            main = ReadFunction(chunk, ref at);
        }

        static int Int(byte[] d, ref int at) { int v = BitConverter.ToInt32(d, at); at += 4; return v; }

        static string String(byte[] d, ref int at)
        {
            int n = Int(d, ref at);
            string s = n > 0 ? Encoding.GetEncoding(28591).GetString(d, at, n - 1) : null;   // the length counts the closing 0
            at += n;
            return s;
        }

        static Function ReadFunction(byte[] d, ref int at)
        {
            var f = new Function();
            String(d, ref at); at += 8 + 4;   // source, the lines it spans, upvalues, parameters, vararg, stack size
            int n = Int(d, ref at);
            f.Code = new uint[n];
            for (int i = 0; i < n; i++) f.Code[i] = BitConverter.ToUInt32(d, at + i * 4);
            at += 4 * n;
            f.Constants = new object[Int(d, ref at)];
            for (int i = 0; i < f.Constants.Length; i++)
            {
                byte type = d[at++];
                if (type == 1) f.Constants[i] = d[at++] != 0;
                else if (type == 3) { f.Constants[i] = (double)BitConverter.ToSingle(d, at); at += 4; }
                else if (type == 4) f.Constants[i] = String(d, ref at);
            }
            for (int i = Int(d, ref at); i > 0; i--) ReadFunction(d, ref at);   // the scripts define none; read past
            int lines = Int(d, ref at);
            at += 4 * lines;                                                   // line numbers
            for (int i = Int(d, ref at); i > 0; i--) { String(d, ref at); at += 8; }   // local names
            for (int i = Int(d, ref at); i > 0; i--) String(d, ref at);               // upvalue names
            return f;
        }

        static bool True(object v) { return v != null && !(v is bool && !(bool)v); }

        static double Number(object v)
        {
            if (v is double) return (double)v;
            double d;
            return v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
        }

        static string Text(object v)
        {
            return v is double ? ((double)v).ToString("0.##############", CultureInfo.InvariantCulture) : v as string ?? "";
        }

        static object Index(object table, object key)
        {
            var t = table as Table;
            object v;
            if (t != null) return key != null && t.TryGetValue(key, out v) ? v : null;
            var library = table as Library;
            if (library != null && key is string) return new HostFunction { Name = library.Name + "." + key };
            return null;
        }

        static bool Equal(object a, object b) { return a == null ? b == null : a.Equals(b); }

        static bool Less(object a, object b)
        {
            if (a is string && b is string) return string.CompareOrdinal((string)a, (string)b) < 0;
            return Number(a) < Number(b);
        }

        /// <summary>Runs the script to its end (or `budget` instructions, against a loop that never ends).</summary>
        public void Run(int budget = 2000000)
        {
            uint[] code = main.Code;
            object[] k = main.Constants, r = new object[256];
            int pc = 0, top = 0;
            Func<int, object> rk = x => x >= 256 ? k[x - 256] : r[x];
            while (pc < code.Length && budget-- > 0)
            {
                uint i = code[pc++];
                int op = (int)(i & 0x3F), a = (int)(i >> 6 & 0xFF), c = (int)(i >> 14 & 0x1FF), b = (int)(i >> 23), bx = (int)(i >> 14), sbx = bx - 131071;
                switch (op)
                {
                    case 0: r[a] = r[b]; break;                                   // MOVE
                    case 1: r[a] = k[bx]; break;                                  // LOADK
                    case 2: r[a] = b != 0; if (c != 0) pc++; break;               // LOADBOOL
                    case 3: for (int j = a; j <= b; j++) r[j] = null; break;      // LOADNIL
                    case 5:                                                       // GETGLOBAL
                        {
                            string name = (string)k[bx];
                            object v;
                            r[a] = globals.TryGetValue(name, out v) ? v : new Library { Name = name };
                            break;
                        }
                    case 6: r[a] = Index(r[b], rk(c)); break;                     // GETTABLE
                    case 7: globals[(string)k[bx]] = r[a]; break;                 // SETGLOBAL
                    case 9:                                                       // SETTABLE
                        {
                            var t = r[a] as Table;
                            object key = rk(b);
                            if (t != null && key != null) t[key] = rk(c);
                            break;
                        }
                    case 10: r[a] = new Table(); break;                           // NEWTABLE
                    case 11: r[a + 1] = r[b]; r[a] = Index(r[b], rk(c)); break;   // SELF
                    case 12: r[a] = Number(rk(b)) + Number(rk(c)); break;         // ADD
                    case 13: r[a] = Number(rk(b)) - Number(rk(c)); break;         // SUB
                    case 14: r[a] = Number(rk(b)) * Number(rk(c)); break;         // MUL
                    case 15: r[a] = Number(rk(b)) / Number(rk(c)); break;         // DIV
                    case 16: { double x = Number(rk(b)), y = Number(rk(c)); r[a] = x - Math.Floor(x / y) * y; break; }   // MOD
                    case 17: r[a] = Math.Pow(Number(rk(b)), Number(rk(c))); break;   // POW
                    case 18: r[a] = -Number(r[b]); break;                         // UNM
                    case 19: r[a] = !True(r[b]); break;                           // NOT
                    case 20: r[a] = r[b] is Table ? (double)((Table)r[b]).Length : (double)Text(r[b]).Length; break;   // LEN
                    case 21: { var s = new StringBuilder(); for (int j = b; j <= c; j++) s.Append(Text(r[j])); r[a] = s.ToString(); break; }   // CONCAT
                    case 22: pc += sbx; break;                                    // JMP
                    case 23: if (Equal(rk(b), rk(c)) != (a != 0)) pc++; break;    // EQ
                    case 24: if (Less(rk(b), rk(c)) != (a != 0)) pc++; break;     // LT
                    case 25: if (!Less(rk(c), rk(b)) != (a != 0)) pc++; break;    // LE
                    case 26: if (True(r[a]) != (c != 0)) pc++; break;             // TEST
                    case 27: if (True(r[b]) == (c != 0)) r[a] = r[b]; else pc++; break;   // TESTSET
                    case 28:                                                      // CALL
                        {
                            int count = b != 0 ? b - 1 : top - a - 1;
                            var args = new object[Math.Max(0, count)];
                            Array.Copy(r, a + 1, args, 0, args.Length);
                            var f = r[a] as HostFunction;
                            object result = f != null ? host(f.Name, args) : null;
                            r[a] = result;
                            if (c == 0) top = a + 1;
                            else for (int j = a + 1; j < a + c - 1; j++) r[j] = null;
                            break;
                        }
                    case 30: return;                                              // RETURN
                    case 31:                                                      // FORLOOP
                        {
                            double step = Number(r[a + 2]), v = Number(r[a]) + step, limit = Number(r[a + 1]);
                            r[a] = v;
                            if (step > 0 ? v <= limit : v >= limit) { pc += sbx; r[a + 3] = v; }
                            break;
                        }
                    case 32: r[a] = Number(r[a]) - Number(r[a + 2]); pc += sbx; break;   // FORPREP
                    case 34:                                                      // SETLIST
                        {
                            if (c == 0) c = (int)code[pc++];
                            var t = r[a] as Table;
                            int count = b != 0 ? b : top - a - 1;
                            for (int j = 1; t != null && j <= count; j++) t[(double)((c - 1) * 50 + j)] = r[a + j];
                            break;
                        }
                    case 35: break;                                               // CLOSE
                    default: throw new NotSupportedException("Lua instruction " + op + " (the stage scripts have none)");
                }
            }
        }

        /// <summary>A number argument (0 when it isn't one).</summary>
        public static double Arg(object[] args, int i) { return i < args.Length ? Number(args[i]) : 0; }

        /// <summary>A text argument (null when it isn't one).</summary>
        public static string Name(object[] args, int i) { return i < args.Length ? args[i] as string : null; }

        public static bool Flag(object[] args, int i) { return i < args.Length && True(args[i]) && !(args[i] is double && (double)args[i] == 0); }
    }
}
