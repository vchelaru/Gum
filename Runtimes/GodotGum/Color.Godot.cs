namespace Gum.XnaCompat;

public partial struct Color
{
    /// <summary>Converts to Godot's <c>Color</c>, so a Gum color can be passed to Godot calls.</summary>
    public static implicit operator Godot.Color(Color color) => Godot.Color.Color8(color.R, color.G, color.B, color.A);

    /// <summary>Converts from Godot's <c>Color</c>.</summary>
    public static implicit operator Color(Godot.Color color) =>
        new Color((byte)color.R8, (byte)color.G8, (byte)color.B8, (byte)color.A8);
}
