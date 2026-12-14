using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

public class TextEffectTests
{
    [Fact]
    public void TheMacsTextEffectsAreReadWithItsDefaults()
    {
        var s = TextStyle.From(System.Text.Json.Nodes.JsonNode.Parse("""
            {"outline":3,"outlineColor":{"r":1,"g":0,"b":0,"a":1},
             "shadowStyle":{"blur":20,"x":2},
             "glow":{"radius":30},
             "gradient":{"color":{"r":0,"g":0,"b":1,"a":1},"angle":0},
             "lineBox":{}}
            """));
        Assert.Equal(3, s.Outline);
        Assert.Equal(1, s.OutlineColor.R);
        Assert.Equal(new TextShadow(new Rgba(0, 0, 0, 0.65), 20, 2, 4), s.ShadowStyle);
        Assert.Equal(30, s.Glow!.Radius);
        Assert.Equal(0.9, s.Glow.Color.A);
        Assert.Equal(0, s.Gradient!.Angle);
        Assert.Equal(1, s.Gradient.Color.B);
        Assert.Equal(new LineBox(), s.LineBox);

        var plain = TextStyle.From(new System.Text.Json.Nodes.JsonObject());
        Assert.Null(plain.Glow);
        Assert.Null(plain.Gradient);
        Assert.Null(plain.LineBox);
        Assert.Equal(new TextShadow(), plain.ShadowStyle);
    }
}
