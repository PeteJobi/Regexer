//The Visual Studio extension runs on .NET Framework, which lacks some of what modern .NET has. This file adds the parts that
//Regexer uses, so the rest of the code can be written for modern .NET. It's left out of the modern .NET build, and
//RegexerShared and RegexerTests include it too.
#if NETFRAMEWORK
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace RegexerV2
{
    internal static class NetFrameworkPolyfills
    {
        extension(int)
        {
            public static int Parse(ReadOnlySpan<char> text) => int.Parse(text.ToString());
            public static int Max(int a, int b) => Math.Max(a, b);
        }

        extension(Capture capture)
        {
            public ReadOnlySpan<char> ValueSpan => capture.Value.AsSpan();
        }

        extension(GroupCollection groups)
        {
            /// <summary>Whether the regex has a group with this name, even if the group didn't match anything.</summary>
            //Every name that isn't in the regex gives the same empty group. A null character can't be in a name.
            public bool ContainsKey(string name) => !ReferenceEquals(groups[name], groups["\0"]);
        }

        public static StringBuilder Append(this StringBuilder builder, ReadOnlySpan<char> text) => builder.Append(text.ToString());

        public static StringBuilder Insert(this StringBuilder builder, int index, ReadOnlySpan<char> text) => builder.Insert(index, text.ToString());

        public static StringBuilder Append(this StringBuilder builder, StringBuilder text, int index, int length) =>
            builder.Append(text.ToString(index, length));

        public static IEnumerable<T> SkipLast<T>(this IEnumerable<T> items, int count)
        {
            var list = items.ToList();
            return list.Take(list.Count - count);
        }
    }

    /// <summary>Lets a <see cref="CaptureCollection"/> be used as a list without copying it.</summary>
    internal sealed class CaptureList(CaptureCollection captures) : IList<Capture>
    {
        public int Count => captures.Count;
        public bool IsReadOnly => true;
        public Capture this[int index] { get => captures[index]; set => throw new NotSupportedException(); }
        public void CopyTo(Capture[] array, int index) => captures.CopyTo(array, index);
        public int IndexOf(Capture item)
        {
            for (var i = 0; i < Count; i++) if (ReferenceEquals(this[i], item)) return i;
            return -1;
        }
        public bool Contains(Capture item) => IndexOf(item) >= 0;
        public IEnumerator<Capture> GetEnumerator() => captures.Cast<Capture>().GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Add(Capture item) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, Capture item) => throw new NotSupportedException();
        public bool Remove(Capture item) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}

namespace System
{
    /// <summary>A position in a list. <c>^1</c> is the last item.</summary>
    internal readonly struct Index(int value, bool fromEnd = false)
    {
        public int GetOffset(int length) => fromEnd ? length - value : value;
        public static implicit operator Index(int value) => new(value);
    }

    /// <summary>A part of a string or list, such as <c>1..^1</c>.</summary>
    internal readonly struct Range(Index start, Index end)
    {
        public Index Start { get; } = start;
        public Index End { get; } = end;
        public static Range StartAt(Index start) => new(start, new Index(0, true));
        public static Range EndAt(Index end) => new(0, end);
        public static Range All => new(0, new Index(0, true));
    }
}

namespace System.Runtime.CompilerServices
{
    //The compiler looks for these by name

    internal static class IsExternalInit;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class RequiredMemberAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class CompilerFeatureRequiredAttribute(string featureName) : Attribute
    {
        public string FeatureName { get; } = featureName;
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    internal sealed class InterpolatedStringHandlerAttribute : Attribute;

    /// <summary>Builds <c>$"..."</c> strings. Without it, they can't contain spans.</summary>
    [InterpolatedStringHandler]
    internal readonly ref struct DefaultInterpolatedStringHandler(int literalLength, int formattedCount)
    {
        private readonly StringBuilder builder = new(literalLength + formattedCount * 8);

        public void AppendLiteral(string text) => builder.Append(text);
        public void AppendFormatted(ReadOnlySpan<char> text) => builder.Append(text.ToString());
        public void AppendFormatted<T>(T value) => builder.Append(value);
        public void AppendFormatted<T>(T value, string? format) =>
            builder.Append(value is IFormattable formattable ? formattable.ToString(format, null) : value?.ToString());
        public string ToStringAndClear() => builder.ToString();
    }
}
#endif
