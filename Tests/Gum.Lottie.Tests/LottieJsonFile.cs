namespace Gum.Lottie.Tests;

/// <summary>Wraps layers and shapes in the smallest Lottie file that holds them: 100x100, 60 frames at 30 a second.</summary>
internal static class LottieJsonFile
{
    public const string RedFill = """{"ty":"fl","c":{"k":[1,0,0,1]},"o":{"k":100}}""";
    public const string Square = """{"ty":"rc","p":{"k":[0,0]},"s":{"k":[10,10]},"r":{"k":0}}""";

    public static LottieFile WithShapes(string shapes, string layerExtras = "", string transform = "{}") =>
        WithLayers(ShapeLayer(shapes, layerExtras, transform));

    public static string ShapeLayer(string shapes, string extras = "", string transform = "{}") =>
        $$"""{"ty":4,"ip":0,"op":60,"st":0,"ks":{{transform}},"shapes":[{{shapes}}]{{(extras == "" ? "" : ",")}}{{extras}}}""";

    public static LottieFile WithLayers(string layers, string assets = "", string version = "5.5.0") => LottieFile.Parse(
        $$"""{"v":"{{version}}","w":100,"h":100,"fr":30,"ip":0,"op":60,"assets":[{{assets}}],"layers":[{{layers}}]}""");

    public static DrawOperation[] Evaluate(this LottieFile file, float frame) =>
        new LottiePlayer(file).Evaluate(frame).ToArray();

    public static DrawOperationKind[] Kinds(this LottieFile file, float frame = 0) =>
        file.Evaluate(frame).Select(operation => operation.Kind).ToArray();
}
