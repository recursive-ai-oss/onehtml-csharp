using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// Value handles made of a reference and two ints keep their array index out of the first int. Passed by value on 64-bit ARM,
/// the two ints share one register with the first in the low half, and a code generator has been seen to bounds-check the low
/// half but address with the whole register; a non-zero second int then sends the access out of range.
/// </summary>
public class HandleLayoutTests
{
    [Theory]
    [InlineData(typeof(MutableNode), "_slot")]
    [InlineData(typeof(ComponentValue), "_index")]
    [InlineData(typeof(ComponentValueList), "_from")]
    [InlineData(typeof(TokenRange), "<From>k__BackingField")]
    [InlineData(typeof(AttributeList), "_start")]
    public void The_index_is_not_the_first_int_field(Type handle, string indexField)
    {
        string[] ints = handle.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => f.FieldType == typeof(int))
            .Select(f => f.Name)
            .ToArray();
        Assert.Equal(2, ints.Length);
        Assert.Contains(indexField, ints);
        Assert.NotEqual(indexField, ints[0]);
    }

    [Fact]
    public void A_handle_with_a_reused_slot_indexes_correctly_when_passed_by_value()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><ul id=u></ul>");
        MutableNode first = d.CreateElement("li");
        d.Release(first);
        d.Commit();
        MutableNode reused = d.CreateElement("li");
        Assert.Equal(first.Slot, reused.Slot);
        Assert.NotEqual((ulong)(uint)reused.Slot, reused.Key); // a non-zero generation in the key's high half

        string?[] table = new string?[d.SlotCapacity];
        long sink = 0;
        for (int i = 0; i < 20_000; i++)
        {
            sink += Store(table, reused, "x");
        }

        Assert.Equal("x", table[reused.Slot]);
        Assert.Equal(20_000, sink);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Store(string?[] table, MutableNode node, string value)
    {
        table[node.Slot] = value;
        return table[node.Slot] is null ? 0 : 1;
    }
}
