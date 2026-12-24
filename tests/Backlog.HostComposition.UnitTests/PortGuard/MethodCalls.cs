using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;

namespace Backlog.HostComposition.UnitTests.PortGuard;

/// <summary>
/// The methods a type's own bodies call or take a delegate of, read from the compiled IL: a text scan
/// cannot tell what type a field has, and misses a call in Razor markup. A method the runtime cannot
/// resolve throws, so an unreadable body never passes as one that calls nothing.
/// </summary>
internal static class MethodCalls
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>The first byte of every two-byte instruction.</summary>
    private const byte TwoBytePrefix = 0xFE;

    private static readonly IReadOnlyDictionary<short, OpCode> Instructions = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(instruction => instruction.Value);

    public static IEnumerable<MethodBase> In(Type type) =>
        type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)).SelectMany(In);

    private static IEnumerable<MethodBase> In(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } il) yield break;

        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;

        for (var at = 0; at < il.Length;)
        {
            var instruction = il[at] == TwoBytePrefix
                ? Instructions[BinaryPrimitives.ReadInt16BigEndian(il.AsSpan(at))]
                : Instructions[il[at]];
            at += instruction.Size;

            if (instruction.OperandType == OperandType.InlineMethod)
                yield return method.Module.ResolveMethod(BitConverter.ToInt32(il, at), typeArguments, methodArguments)!;

            at += OperandSize(instruction.OperandType, il, at);
        }
    }

    private static int OperandSize(OperandType operand, byte[] il, int at) => operand switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        // A jump table: its length, then that many four-byte targets.
        OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
        _ => 4,
    };
}
