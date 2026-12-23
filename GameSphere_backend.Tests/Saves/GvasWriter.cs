#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Writes invented Unreal saves (GVAS) in memory. Each property is its bytes, ready to be put in a list.</summary>
internal static class Gvas
{
    public static byte[] Save(params byte[][] properties) => Save(3, 522, 1009, 3, properties);

    public static byte[] Save(int version, int ue4, int ue5, int customFormat, params byte[][] properties) => Join(
        [
            "GVAS"u8.ToArray(), Number(version), Number(ue4), version >= 3 ? Number(ue5) : [],
            BitConverter.GetBytes((ushort)5), BitConverter.GetBytes((ushort)3), BitConverter.GetBytes((ushort)2), Number(1234), Text("++UE5+Release-5.3"),
            Number(customFormat), Number(2), new byte[40], Text("/Script/Invented.InventedSave"),
            List(properties), new byte[4],
        ]);

    public static byte[] Header() => Save()[..^(List().Length + 4)];

    public static byte[] Join(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    public static byte[] Number(int value) => BitConverter.GetBytes(value);

    /// <summary>A text as Unreal writes it: its length with the final zero, negative for UTF-16.</summary>
    public static byte[] Text(string value)
    {
        if (value.Length == 0)
        {
            return Number(0);
        }

        return value.All(char.IsAscii)
            ? Join(Number(value.Length + 1), Encoding.ASCII.GetBytes(value), [0])
            : Join(Number(-(value.Length + 1)), Encoding.Unicode.GetBytes(value), [0, 0]);
    }

    /// <summary>Properties and the "None" that ends them.</summary>
    public static byte[] List(params byte[][] properties) => Join([.. properties, Text("None")]);

    public static byte[] Property(string name, string type, byte[] content, byte[]? typeData = null, int? size = null, int index = 0) => Join(
        Text(name), Text(type), Number(size ?? content.Length), Number(index), typeData ?? [], [0], content);

    public static byte[] Int(string name, int value) => Property(name, "IntProperty", Number(value));

    public static byte[] Int8(string name, sbyte value) => Property(name, "Int8Property", [(byte)value]);

    public static byte[] Int16(string name, short value) => Property(name, "Int16Property", BitConverter.GetBytes(value));

    public static byte[] Int64(string name, long value) => Property(name, "Int64Property", BitConverter.GetBytes(value));

    public static byte[] UInt16(string name, ushort value) => Property(name, "UInt16Property", BitConverter.GetBytes(value));

    public static byte[] UInt32(string name, uint value) => Property(name, "UInt32Property", BitConverter.GetBytes(value));

    public static byte[] UInt64(string name, ulong value) => Property(name, "UInt64Property", BitConverter.GetBytes(value));

    public static byte[] Float(string name, float value) => Property(name, "FloatProperty", BitConverter.GetBytes(value));

    public static byte[] Double(string name, double value) => Property(name, "DoubleProperty", BitConverter.GetBytes(value));

    public static byte[] Byte(string name, byte value) => Property(name, "ByteProperty", [value], Text("None"));

    public static byte[] EnumByte(string name, string enumName, string value) => Property(name, "ByteProperty", Text(value), Text(enumName));

    public static byte[] Enum(string name, string enumName, string value) => Property(name, "EnumProperty", Text(value), Text(enumName));

    public static byte[] Bool(string name, bool value) => Property(name, "BoolProperty", [], [value ? (byte)1 : (byte)0]);

    public static byte[] Str(string name, string value) => Property(name, "StrProperty", Text(value));

    public static byte[] Name(string name, string value) => Property(name, "NameProperty", Text(value));

    public static byte[] Struct(string name, params byte[][] properties) => RawStruct(name, "Invented", List(properties));

    public static byte[] RawStruct(string name, string structName, byte[] content) =>
        Property(name, "StructProperty", content, Join(Text(structName), new byte[16]));

    public static byte[] Array(string name, string inner, params byte[][] elements) =>
        Property(name, "ArrayProperty", Join([Number(elements.Length), .. elements]), Text(inner));

    /// <summary>A list of structs, with the tag that says which struct it is. Each element is its properties.</summary>
    public static byte[] Structs(string name, params byte[][][] elements)
    {
        var content = Join(elements.Select(element => List(element)).ToArray());
        var tag = Join(Text(name), Text("StructProperty"), Number(content.Length), Number(0), Text("Invented"), new byte[16], [0]);
        return Property(name, "ArrayProperty", Join(Number(elements.Length), tag, content), Text("StructProperty"));
    }

    public static byte[] Set(string name, string inner, int removed, params byte[][] elements) =>
        Property(name, "SetProperty", Join([Number(removed), Number(elements.Length), .. elements]), Text(inner));

    public static byte[] Map(string name, string keyType, string valueType, params (byte[] Key, byte[] Value)[] pairs) =>
        Map(name, keyType, valueType, 0, pairs);

    public static byte[] Map(string name, string keyType, string valueType, int removed, params (byte[] Key, byte[] Value)[] pairs) => Property(
        name, "MapProperty", Join([Number(removed), Number(pairs.Length), .. pairs.SelectMany(pair => new[] { pair.Key, pair.Value })]),
        Join(Text(keyType), Text(valueType)));
}
