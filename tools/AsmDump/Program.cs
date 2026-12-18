using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

namespace AsmDump
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length < 2)
            {
                Console.Error.WriteLine("usage: AsmDump <command> <assembly> [pattern] [-out file]");
                Console.Error.WriteLine("commands: types, find, type, il, strings, refs, stats");
                return 2;
            }

            string cmd = args[0];
            string asmPath = Path.GetFullPath(args[1]);
            string pattern = args.Length > 2 && !args[2].StartsWith("-") ? args[2] : null;
            string outFile = null;
            int idx = Array.IndexOf(args, "-out");
            if (idx > 0 && idx + 1 < args.Length) outFile = Path.GetFullPath(args[idx + 1]);

            TextWriter w = outFile == null ? Console.Out : new StreamWriter(outFile, false, new UTF8Encoding(false));
            try
            {
                using (var fs = File.OpenRead(asmPath))
                using (var pe = new PEReader(fs))
                {
                    var md = pe.GetMetadataReader();
                    var d = new Dumper(pe, md, w);
                    switch (cmd.ToLowerInvariant())
                    {
                        case "types": d.ListTypes(pattern); break;
                        case "find": d.Find(pattern); break;
                        case "type": d.DumpTypes(pattern, false); break;
                        case "typefull": d.DumpTypes(pattern, true); break;
                        case "il": d.DumpIl(pattern); break;
                        case "strings": d.DumpStrings(pattern); break;
                        case "refs": d.Refs(); break;
                        case "attrs": d.DumpAttrs(pattern); break;
                        case "stats": d.Stats(); break;
                        default: Console.Error.WriteLine("unknown command " + cmd); return 2;
                    }
                }
            }
            finally
            {
                if (outFile != null) { w.Flush(); w.Dispose(); Console.WriteLine("written: " + outFile); }
            }
            return 0;
        }
    }

    internal sealed class Dumper
    {
        private readonly PEReader _pe;
        private readonly MetadataReader _md;
        private readonly TextWriter _w;
        private readonly SigProvider _sig;

        private static readonly Dictionary<ushort, OpCode> OneByte = new Dictionary<ushort, OpCode>();
        private static readonly Dictionary<ushort, OpCode> TwoByte = new Dictionary<ushort, OpCode>();

        static Dumper()
        {
            foreach (var f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (f.FieldType != typeof(OpCode)) continue;
                var op = (OpCode)f.GetValue(null);
                ushort v = unchecked((ushort)op.Value);
                if (v < 0x100) OneByte[v] = op; else TwoByte[(ushort)(v & 0xFF)] = op;
            }
        }

        public Dumper(PEReader pe, MetadataReader md, TextWriter w)
        {
            _pe = pe; _md = md; _w = w; _sig = new SigProvider(md);
        }

        private string TypeName(TypeDefinitionHandle h)
        {
            var td = _md.GetTypeDefinition(h);
            string name = _md.GetString(td.Name);
            var decl = td.GetDeclaringType();
            if (!decl.IsNil) return TypeName(decl) + "+" + name;
            string ns = _md.GetString(td.Namespace);
            return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
        }

        private static Regex MakeRegex(string p) =>
            p == null ? null : new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public void ListTypes(string pattern)
        {
            var rx = MakeRegex(pattern);
            int n = 0;
            foreach (var h in _md.TypeDefinitions)
            {
                var name = TypeName(h);
                if (rx != null && !rx.IsMatch(name)) continue;
                n++;
                _w.WriteLine(name);
            }
            _w.WriteLine("### total " + n);
        }

        public void Stats()
        {
            int types = 0, methods = 0, fields = 0;
            foreach (var h in _md.TypeDefinitions)
            {
                var td = _md.GetTypeDefinition(h);
                types++;
                methods += td.GetMethods().Count;
                fields += td.GetFields().Count;
            }
            _w.WriteLine($"types={types} methods={methods} fields={fields} typerefs={_md.TypeReferences.Count} memberrefs={_md.MemberReferences.Count} ");
        }

        public void Refs()
        {
            foreach (var h in _md.AssemblyReferences)
            {
                var ar = _md.GetAssemblyReference(h);
                _w.WriteLine($"{_md.GetString(ar.Name)} {ar.Version}");
            }
        }

        public void DumpStrings(string pattern)
        {
            var rx = MakeRegex(pattern);
            int i = 0;
            foreach (var th in _md.TypeDefinitions)
            {
                var td = _md.GetTypeDefinition(th);
                foreach (var mh in td.GetMethods())
                {
                    var m = _md.GetMethodDefinition(mh);
                    if (m.RelativeVirtualAddress == 0) continue;
                    MethodBodyBlock body;
                    try { body = _pe.GetMethodBody(m.RelativeVirtualAddress); } catch { continue; }
                    var il = body.GetILBytes();
                    if (il == null) continue;
                    int pos = 0;
                    while (pos < il.Length)
                    {
                        int start = pos;
                        ushort code = il[pos++];
                        OpCode op;
                        if (code == 0xFE && pos < il.Length) { if (!TwoByte.TryGetValue(il[pos++], out op)) break; }
                        else if (!OneByte.TryGetValue(code, out op)) break;
                        if (op.OperandType == OperandType.InlineString)
                        {
                            int tok = BitConverter.ToInt32(il, pos);
                            string s;
                            try { s = _md.GetUserString(MetadataTokens.UserStringHandle(tok & 0xFFFFFF)); } catch { s = null; }
                            if (s != null && (rx == null || rx.IsMatch(s)))
                            {
                                i++;
                                _w.WriteLine($"{TypeName(th)}::{_md.GetString(m.Name)}  {Escape(s)}");
                            }
                        }
                        ReadOperand(op.OperandType, il, ref pos, start);
                    }
                }
            }
            _w.WriteLine("### strings " + i);
        }

        private static string Fmt(string ret, System.Collections.Immutable.ImmutableArray<string> ps) =>
            "(" + string.Join(", ", ps) + ") : " + ret;

        private static string Escape(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (char.IsControl(c)) sb.Append("\\u").Append(((int)c).ToString("X4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public void Find(string pattern)
        {
            var rx = MakeRegex(pattern);
            foreach (var th in _md.TypeDefinitions)
            {
                var td = _md.GetTypeDefinition(th);
                string tname = TypeName(th);
                bool typeHit = rx == null || rx.IsMatch(tname);
                if (typeHit) _w.WriteLine("TYPE " + tname);
                foreach (var mh in td.GetMethods())
                {
                    var m = _md.GetMethodDefinition(mh);
                    string mn = _md.GetString(m.Name);
                    if (rx == null || rx.IsMatch(mn) || typeHit)
                        _w.WriteLine($"  M {tname}.{mn}");
                }
                foreach (var fh in td.GetFields())
                {
                    var f = _md.GetFieldDefinition(fh);
                    string fn = _md.GetString(f.Name);
                    if (rx == null || rx.IsMatch(fn) || typeHit)
                        _w.WriteLine($"  F {tname}.{fn}");
                }
            }
        }

        public void DumpAttrs(string pattern)
        {
            var rx = MakeRegex(pattern);
            foreach (var th in _md.TypeDefinitions)
            {
                var td = _md.GetTypeDefinition(th);
                string tname = TypeName(th);
                ReportAttr(rx, "TYPE " + tname, td.GetCustomAttributes());
                foreach (var mh in td.GetMethods())
                {
                    var m = _md.GetMethodDefinition(mh);
                    ReportAttr(rx, "  M " + tname + "." + _md.GetString(m.Name), m.GetCustomAttributes());
                }
                foreach (var fh in td.GetFields())
                {
                    var f = _md.GetFieldDefinition(fh);
                    ReportAttr(rx, "  F " + tname + "." + _md.GetString(f.Name), f.GetCustomAttributes());
                }
            }
        }

        private void ReportAttr(Regex rx, string subject, CustomAttributeHandleCollection attrs)
        {
            foreach (var ah in attrs)
            {
                var ca = _md.GetCustomAttribute(ah);
                string an = AttrTypeName(ca);
                if (rx != null && !rx.IsMatch(an)) continue;
                _w.WriteLine(subject + "  [" + an + "]");
            }
        }

        private string AttrTypeName(CustomAttribute ca)
        {
            try
            {
                if (ca.Constructor.Kind == HandleKind.MemberReference)
                {
                    var mr = _md.GetMemberReference((MemberReferenceHandle)ca.Constructor);
                    return HandleName(mr.Parent);
                }
                if (ca.Constructor.Kind == HandleKind.MethodDefinition)
                {
                    var md2 = _md.GetMethodDefinition((MethodDefinitionHandle)ca.Constructor);
                    return TypeName(md2.GetDeclaringType());
                }
            }
            catch { }
            return "?";
        }

        public void DumpTypes(string pattern, bool full)
        {
            var rx = MakeRegex(pattern);
            foreach (var th in _md.TypeDefinitions)
            {
                var name = TypeName(th);
                if (rx != null && !rx.IsMatch(name)) continue;
                DumpType(th, full);
            }
        }

        private void DumpType(TypeDefinitionHandle th, bool withBody)
        {
            var td = _md.GetTypeDefinition(th);
            var bt = td.BaseType;
            _w.WriteLine("=== " + TypeName(th) + " : " + (bt.IsNil ? "-" : HandleName(bt)));
            foreach (var ih in td.GetInterfaceImplementations())
            {
                var ii = _md.GetInterfaceImplementation(ih);
                _w.WriteLine("   implements " + HandleName(ii.Interface));
            }
            foreach (var fh in td.GetFields())
            {
                var f = _md.GetFieldDefinition(fh);
                string type;
                try { type = f.DecodeSignature(_sig, null); } catch { type = "?"; }
                _w.WriteLine($"   FIELD {type} {_md.GetString(f.Name)}");
            }
            foreach (var ph in td.GetProperties())
            {
                var p = _md.GetPropertyDefinition(ph);
                string type;
                try { type = p.DecodeSignature(_sig, null).ReturnType; } catch { type = "?"; }
                _w.WriteLine($"   PROP {type} {_md.GetString(p.Name)}");
            }
            foreach (var mh in td.GetMethods())
            {
                var m = _md.GetMethodDefinition(mh);
                string sig;
                try { var ms = m.DecodeSignature(_sig, null); sig = Fmt(ms.ReturnType, ms.ParameterTypes); } catch { sig = "?()"; }
                _w.WriteLine($"   METHOD {_md.GetString(m.Name)}{sig}  @0x{MetadataTokens.GetToken(mh):X8}");
                if (withBody) DumpBody(m);
            }
        }

        private string HandleName(EntityHandle h)
        {
            try
            {
                switch (h.Kind)
                {
                    case HandleKind.TypeDefinition: return TypeName((TypeDefinitionHandle)h);
                    case HandleKind.TypeReference:
                        {
                            var tr = _md.GetTypeReference((TypeReferenceHandle)h);
                            string ns = _md.GetString(tr.Namespace);
                            string n = _md.GetString(tr.Name);
                            return string.IsNullOrEmpty(ns) ? n : ns + "." + n;
                        }
                    case HandleKind.TypeSpecification:
                        {
                            var ts = _md.GetTypeSpecification((TypeSpecificationHandle)h);
                            return ts.DecodeSignature(_sig, null);
                        }
                    case HandleKind.MemberReference:
                        {
                            var mr = _md.GetMemberReference((MemberReferenceHandle)h);
                            string parent = mr.Parent.IsNil ? "?" : HandleName(mr.Parent);
                            string n = _md.GetString(mr.Name);
                            try
                            {
                                var ms2 = mr.DecodeMethodSignature(_sig, null);
                                return parent + "." + n + Fmt(ms2.ReturnType, ms2.ParameterTypes);
                            }
                            catch
                            {
                                try { return parent + "." + n + " : " + mr.DecodeFieldSignature(_sig, null); }
                                catch { return parent + "." + n; }
                            }
                        }
                    case HandleKind.MethodDefinition:
                        {
                            var m = _md.GetMethodDefinition((MethodDefinitionHandle)h);
                            var owner = m.GetDeclaringType();
                            return TypeName(owner) + "." + _md.GetString(m.Name);
                        }
                    case HandleKind.FieldDefinition:
                        {
                            var f = _md.GetFieldDefinition((FieldDefinitionHandle)h);
                            var owner = f.GetDeclaringType();
                            return TypeName(owner) + "." + _md.GetString(f.Name);
                        }
                    case HandleKind.MethodSpecification:
                        {
                            var ms = _md.GetMethodSpecification((MethodSpecificationHandle)h);
                            return HandleName(ms.Method);
                        }

                    case HandleKind.AssemblyReference:
                        return _md.GetString(_md.GetAssemblyReference((AssemblyReferenceHandle)h).Name);
                }
                return h.Kind.ToString();
            }
            catch (Exception e)
            {
                return "<" + h.Kind + ":" + e.GetType().Name + ">";
            }
        }

        public void DumpIl(string pattern)
        {
            // pattern: TypeRegex[::MethodRegex]
            string typePat = pattern, methodPat = null;
            int split = pattern.IndexOf("::", StringComparison.Ordinal);
            if (split >= 0) { typePat = pattern.Substring(0, split); methodPat = pattern.Substring(split + 2); }
            var trx = new Regex(typePat, RegexOptions.IgnoreCase);
            var mrx = methodPat == null ? null : new Regex(methodPat, RegexOptions.IgnoreCase);
            foreach (var th in _md.TypeDefinitions)
            {
                if (!trx.IsMatch(TypeName(th))) continue;
                var td = _md.GetTypeDefinition(th);
                foreach (var mh in td.GetMethods())
                {
                    var m = _md.GetMethodDefinition(mh);
                    string mn = _md.GetString(m.Name);
                    if (mrx != null && !mrx.IsMatch(mn)) continue;
                    string sig;
                    try { var ms = m.DecodeSignature(_sig, null); sig = Fmt(ms.ReturnType, ms.ParameterTypes); } catch { sig = "?"; }
                    _w.WriteLine($"=== {TypeName(th)}.{mn}{sig}");
                    DumpBody(m);
                }
            }
        }

        private void DumpBody(MethodDefinition m)
        {
            if (m.RelativeVirtualAddress == 0) { _w.WriteLine("      <no body>"); return; }
            MethodBodyBlock body;
            try { body = _pe.GetMethodBody(m.RelativeVirtualAddress); }
            catch (Exception e) { _w.WriteLine("      <body error " + e.Message + ">"); return; }
            var il = body.GetILBytes() ?? Array.Empty<byte>();
            int pos = 0;
            while (pos < il.Length)
            {
                int start = pos;
                ushort code = il[pos++];
                OpCode op;
                if (code == 0xFE && pos < il.Length)
                {
                    ushort c2 = il[pos++];
                    if (!TwoByte.TryGetValue(c2, out op)) { _w.WriteLine($"   {start:X4}: <bad opcode FE {c2:X2}>"); return; }
                }
                else if (!OneByte.TryGetValue(code, out op))
                {
                    _w.WriteLine($"   {start:X4}: <bad opcode {code:X2}>");
                    return;
                }
                string operand = ReadOperand(op.OperandType, il, ref pos, start);
                _w.WriteLine($"   {start:X4}: {op.Name,-12} {operand}");
            }
        }

        private string ReadOperand(OperandType t, byte[] il, ref int pos, int start)
        {
            switch (t)
            {
                case OperandType.InlineNone: return "";
                case OperandType.ShortInlineI: return ((sbyte)il[pos++]).ToString();
                case OperandType.InlineI: { int v = BitConverter.ToInt32(il, pos); pos += 4; return v.ToString(); }
                case OperandType.InlineI8: { long v = BitConverter.ToInt64(il, pos); pos += 8; return v.ToString(); }
                case OperandType.ShortInlineR: { float v = BitConverter.ToSingle(il, pos); pos += 4; return v.ToString("R"); }
                case OperandType.InlineR: { double v = BitConverter.ToDouble(il, pos); pos += 8; return v.ToString("R"); }
                case OperandType.ShortInlineBrTarget:
                    {
                        sbyte d = (sbyte)il[pos++];
                        return "IL_" + (pos + d).ToString("X4");
                    }
                case OperandType.InlineBrTarget:
                    {
                        int d = BitConverter.ToInt32(il, pos); pos += 4;
                        return "IL_" + (pos + d).ToString("X4");
                    }
                case OperandType.InlineSwitch:
                    {
                        int n = BitConverter.ToInt32(il, pos); pos += 4;
                        int basePos = pos + 4 * n;
                        var parts = new List<string>();
                        for (int i = 0; i < n; i++)
                        {
                            int d = BitConverter.ToInt32(il, pos); pos += 4;
                            parts.Add("IL_" + (basePos + d).ToString("X4"));
                        }
                        return "(" + string.Join(", ", parts) + ")";
                    }
                case OperandType.ShortInlineVar: return "V" + il[pos++];
                case OperandType.InlineVar: { ushort v = BitConverter.ToUInt16(il, pos); pos += 2; return "V" + v; }
                case OperandType.InlineString:
                    {
                        int tok = BitConverter.ToInt32(il, pos); pos += 4;
                        try { return "\"" + Escape(_md.GetUserString(MetadataTokens.UserStringHandle(tok & 0xFFFFFF)) ) + "\""; }
                        catch { return "0x" + tok.ToString("X8"); }
                    }
                default:
                    {
                        int tok = BitConverter.ToInt32(il, pos); pos += 4;
                        string name;
                        try { name = HandleName(MetadataTokens.EntityHandle(tok)); }
                        catch { name = "0x" + tok.ToString("X8"); }
                        return name;
                    }
            }
        }
    }

    internal sealed class SigProvider : ISignatureTypeProvider<string, object>
    {
        private readonly MetadataReader _md;
        public SigProvider(MetadataReader md) { _md = md; }

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";
        public string GetByReferenceType(string elementType) => "ref " + elementType;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
        public string GetGenericInstantiation(string genericType, System.Collections.Immutable.ImmutableArray<string> typeArguments) =>
            genericType + "<" + string.Join(", ", typeArguments) + ">";
        public string GetGenericMethodParameter(object genericContext, int index) => "!!" + index;
        public string GetGenericTypeParameter(object genericContext, int index) => "!" + index;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetPinnedType(string elementType) => elementType;
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString().ToLowerInvariant()
            .Replace("boolean", "bool").Replace("char", "char").Replace("string", "string")
            .Replace("object", "object").Replace("single", "float").Replace("uint32", "uint")
            .Replace("int32", "int").Replace("int16", "short").Replace("uint16", "ushort")
            .Replace("int64", "long").Replace("uint64", "ulong").Replace("byte", "byte").Replace("sbyte", "sbyte");
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            FullName(reader.GetTypeDefinition(handle).Namespace, reader.GetTypeDefinition(handle).Name, handle);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var tr = reader.GetTypeReference(handle);
            return Join(reader.GetString(tr.Namespace), reader.GetString(tr.Name));
        }
        public string GetTypeFromSpecification(MetadataReader reader, object genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }

        private string FullName(StringHandle ns, StringHandle name, TypeDefinitionHandle h)
        {
            var td = _md.GetTypeDefinition(h);
            var decl = td.GetDeclaringType();
            if (!decl.IsNil) return GetTypeFromDefinition(_md, decl, 0) + "+" + _md.GetString(name);
            return Join(_md.GetString(ns), _md.GetString(name));
        }

        private static string Join(string ns, string name) => string.IsNullOrEmpty(ns) ? name : ns + "." + name;
    }
}




