// net48 polyfill 集合：C# 9-11 特性在 net48 需手动定义的类型
// 来源：acad v1.0.0 基线为 net8 自带——gcad 双 net48 壳需要这些 polyfill
// 命名空间必须与编译器要求的完全一致
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }

    [AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute
    {
        public RequiredMemberAttribute() { }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, AllowMultiple = false, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName) { FeatureName = featureName; }
        public string FeatureName { get; }
        public bool IsOptional { get; set; }
    }

    // 序 2 补（壳入口 BootDiag.ModuleInitializer 需要）——net5+ 内建，net48 手动 polyfill
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute
    {
        public ModuleInitializerAttribute() { }
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
    internal sealed class StringSyntaxAttribute : Attribute
    {
        public const string CompositeFormat = "CompositeFormat";
        public StringSyntaxAttribute(string syntax) { Syntax = syntax; }
        public string Syntax { get; }
    }
}

namespace System
{
    // net48 polyfill：Range/Index（C# 8 范围运算符）
    internal readonly struct Index
    {
        private readonly int _value;
        public Index(int value, bool fromEnd = false) { if (fromEnd) value = ~value; _value = value; }
        public static Index Start => new Index(0);
        public static Index End => new Index(~0);
        public int Value => _value < 0 ? ~_value : _value;
        public bool IsFromEnd => _value < 0;
        public int GetOffset(int length) { var off = _value; if (IsFromEnd) off += length; return off; }
        public static implicit operator Index(int value) => new Index(value);
        public override string ToString() => IsFromEnd ? "^" + Value.ToString() : Value.ToString();
    }

    internal readonly struct Range
    {
        public Index Start { get; }
        public Index End { get; }
        public Range(Index start, Index end) { Start = start; End = end; }
        public static Range All => new Range(Index.Start, Index.End);
        public (int Offset, int Length) GetOffsetAndLength(int length)
        {
            int start = Start.IsFromEnd ? length - Start.Value : Start.Value;
            int end = End.IsFromEnd ? length - End.Value : End.Value;
            return (start, end - start);
        }
    }
}

namespace System.Collections.Generic
{
    // net48 polyfill：KeyValuePair Deconstruct（C# 7 解构语法支持）
    internal static class KeyValuePairDeconstructExtensions
    {
        public static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> pair, out TKey key, out TValue value)
        {
            key = pair.Key;
            value = pair.Value;
        }
    }
}
