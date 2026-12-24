using System;
using System.Linq;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // The border shorthands as getComputedStyle writes them: built from the computed values of their longhands, shortest form, and empty when the
    // longhands cannot be written as one value (CSSOM 6.7.2 "serialize a CSS declaration block"; Chrome shows `border` empty when the sides differ).
    // Null for any other property, so the caller goes on to the ordinary paths. Logical sides never reach here by their own names: a logical
    // side such as `border-block-start` has already been read as the physical `border-top` that it is under this element's writing mode.
    private string? ComputedBorderShorthand(string name)
    {
        switch (name)
        {
            case "border-top" or "border-right" or "border-bottom" or "border-left":
                return Side(name);
            case "border-width" or "border-style" or "border-color":
            {
                string kind = name[7..];
                return Shortest4(Computed("border-top-" + kind), Computed("border-right-" + kind), Computed("border-bottom-" + kind), Computed("border-left-" + kind));
            }

            case "border":
            {
                string top = Side("border-top");
                return top == Side("border-right") && top == Side("border-bottom") && top == Side("border-left") ? top : string.Empty;
            }

            case "border-block" or "border-inline":
            {
                string start = SideOf(name + "-start");
                return start == SideOf(name + "-end") ? start : string.Empty;
            }

            case "border-block-width" or "border-block-style" or "border-block-color" or "border-inline-width" or "border-inline-style" or "border-inline-color":
            {
                int dash = name.LastIndexOf('-');
                string axis = name[..dash];
                string kind = name[(dash + 1)..];
                string a = Computed(axis + "-start-" + kind);
                string b = Computed(axis + "-end-" + kind);
                return a == b ? a : a + " " + b;
            }

            case "border-radius":
                return Shorthands.SerializeBorderRadius(GetComputedValue(PropertyIds.BorderTopLeftRadius), GetComputedValue(PropertyIds.BorderTopRightRadius), GetComputedValue(PropertyIds.BorderBottomRightRadius), GetComputedValue(PropertyIds.BorderBottomLeftRadius));
            case "border-image":
                return SerializeBorderImage(Computed);
            default:
                return null;
        }

        string Side(string side) => Computed(side + "-width") + " " + Computed(side + "-style") + " " + Computed(side + "-color");
        string SideOf(string logicalSide) => Computed(logicalSide + "-width") + " " + Computed(logicalSide + "-style") + " " + Computed(logicalSide + "-color");
        string Computed(string property) => GetComputedValue(property);
    }

    private static string Shortest4(string top, string right, string bottom, string left) => Shorthands.Shortest([top, right, bottom, left]);

    // border-image (CSS Backgrounds 3 section 6): <source> <slice> / <width> / <outset> <repeat>. With a source every part is written, as Chrome does; without
    // one the value is `none` (the other parts then only matter to the longhands).
    private static string SerializeBorderImage(Func<string, string> read)
    {
        string source = read("border-image-source");
        if (source.Length == 0 || source == "none")
        {
            return "none";
        }

        static string Part(string text, string initial) => text.Length == 0 ? initial : text;
        return source + " " + Part(read("border-image-slice"), "100%") + " / " + Part(read("border-image-width"), "1") + " / " + Part(read("border-image-outset"), "0") + " "
            + Part(read("border-image-repeat"), "stretch");
    }
}
