using System;
using System.Collections.Generic;
using System.Numerics;

namespace Gum.Lottie;

/// <summary>Lists what to draw for any frame of a <see cref="LottieFile"/>, for one instance of the animation.</summary>
internal sealed class LottiePlayer
{
    /// <summary>The operations of one layer, which stay the same objects for as long as the player lives.</summary>
    private sealed class LayerState
    {
        public LayerState(LottieLayer layer)
        {
            Layer = layer;
            Opacity = new DrawOperation(DrawOperationKind.PushLayer);
            Clip = new DrawOperation(DrawOperationKind.PushClip);
            Shapes = new DrawOperation?[layer.ShapeOperationCount];
            MaskPaths = new DrawOperation[layer.Masks.Length];
            MaskBackgrounds = new DrawOperation[layer.Masks.Length];
            MaskClips = new DrawOperation[layer.Masks.Length];
            for (int i = 0; i < layer.Masks.Length; i++)
            {
                MaskPaths[i] = new DrawOperation(DrawOperationKind.Fill) { Color = Vector4.One };
                MaskBackgrounds[i] = new DrawOperation(DrawOperationKind.Fill) { Color = Vector4.One };
                MaskClips[i] = new DrawOperation(DrawOperationKind.PushClip);
            }
            Children = CreateStates(layer.Composition);
        }

        public LottieLayer Layer { get; }
        public DrawOperation Opacity { get; }
        public DrawOperation Clip { get; }
        public DrawOperation? Solid { get; set; }

        /// <summary>By the index of the paint or group.</summary>
        public DrawOperation?[] Shapes { get; }
        public DrawOperation[] MaskPaths { get; }
        public DrawOperation[] MaskBackgrounds { get; }
        public DrawOperation[] MaskClips { get; }
        public LayerState[] Children { get; }
    }

    private static readonly DrawOperation PopClip = new DrawOperation(DrawOperationKind.PopClip);
    private static readonly DrawOperation PushMask = new DrawOperation(DrawOperationKind.PushMask);
    private static readonly DrawOperation PushInvertedMask = new DrawOperation(DrawOperationKind.PushInvertedMask);
    private static readonly DrawOperation ApplyMask = new DrawOperation(DrawOperationKind.ApplyMask);
    private static readonly DrawOperation PopMask = new DrawOperation(DrawOperationKind.PopMask);
    private static readonly DrawOperation PopLayer = new DrawOperation(DrawOperationKind.PopLayer);

    private readonly LayerState[] _layers;
    private readonly List<DrawOperation> _output;
    private readonly Contour _canvas;
    private readonly Stack<List<Contour[]>> _freePathLists;
    private readonly List<TrimItem> _trims;
    private float? _frame;

    public LottiePlayer(LottieFile file)
    {
        File = file;
        _layers = CreateStates(file.Layers);
        _output = new List<DrawOperation>();
        Vector2 size = new Vector2(file.Width, file.Height);
        _canvas = Contour.Rectangle(size / 2, size, 0, false);
        _freePathLists = new Stack<List<Contour[]>>();
        _trims = new List<TrimItem>();
    }

    public LottieFile File { get; }

    /// <summary>
    /// What to draw for a frame, bottom first. The list and its operations are reused by the next call. A frame outside
    /// the animation shows its first or last picture.
    /// </summary>
    public IReadOnlyList<DrawOperation> Evaluate(float frame)
    {
        // Layers end before the last frame, so the end itself would be empty.
        frame = Math.Clamp(frame, File.FirstFrame, MathF.BitDecrement(File.LastFrame));
        if (_frame != frame)
        {
            _frame = frame;
            _output.Clear();
            AddLayers(_layers, frame, Matrix3x2.Identity);
        }
        return _output;
    }

    private static LayerState[] CreateStates(LottieLayer[] layers)
    {
        LayerState[] states = new LayerState[layers.Length];
        for (int i = 0; i < states.Length; i++)
        {
            states[i] = new LayerState(layers[i]);
        }
        return states;
    }

    private void AddLayers(LayerState[] states, float time, Matrix3x2 world)
    {
        for (int i = states.Length - 1; i >= 0; i--)
        {
            LottieLayer layer = states[i].Layer;
            if (layer.Kind == LottieLayerKind.None || time < layer.InPoint || time >= layer.OutPoint)
            {
                continue;
            }
            float opacity = layer.Transform.OpacityAt(time);
            if (opacity > 0)
            {
                AddLayer(states[i], time, layer.MatrixAt(time) * world, opacity);
            }
        }
    }

    private void AddLayer(LayerState state, float time, Matrix3x2 world, float opacity)
    {
        LottieLayer layer = state.Layer;
        int start = _output.Count;
        _output.Add(state.Opacity);
        int maskCount = layer.Masks.Length;
        BeginMasks(state, maskCount - 1, time, world);
        int contentStart = _output.Count;
        switch (layer.Kind)
        {
            case LottieLayerKind.Shapes:
                List<Contour[]> paths = TakePathList();
                AddGroup(state, layer.Shapes, time, world, paths);
                ReturnPathList(paths);
                // Groups are listed top first.
                _output.Reverse(contentStart, _output.Count - contentStart);
                break;
            case LottieLayerKind.Solid:
                AddSolid(state, world);
                break;
            case LottieLayerKind.Composition:
                AddComposition(state, time, world);
                break;
        }
        if (_output.Count == contentStart)
        {
            _output.RemoveRange(start, _output.Count - start);
            return;
        }
        EndMasks(layer, maskCount - 1, time);
        FinishFade(start, opacity, state.Opacity, PopLayer);
    }

    private void AddSolid(LayerState state, Matrix3x2 world)
    {
        if (state.Solid == null)
        {
            state.Solid = new DrawOperation(DrawOperationKind.Fill) { Color = state.Layer.SolidColor };
            state.Solid.Path.Add(Contour.Rectangle(state.Layer.Size / 2, state.Layer.Size, 0, false));
        }
        state.Solid.Opacity = 1;
        state.Solid.Transform = world;
        _output.Add(state.Solid);
    }

    private void AddComposition(LayerState state, float time, Matrix3x2 world)
    {
        LottieLayer layer = state.Layer;
        float childTime = layer.TimeRemap != null
            ? layer.TimeRemap.NumberAt(time) * File.FrameRate
            : (time - layer.StartTime) / layer.Stretch;
        bool needsClip = !CoversCanvas(layer.Size, world);
        int start = _output.Count;
        if (needsClip)
        {
            state.Clip.ClipSize = layer.Size;
            state.Clip.Transform = world;
            _output.Add(state.Clip);
        }
        int contentStart = _output.Count;
        AddLayers(state.Children, childTime, world);
        if (_output.Count == contentStart)
        {
            _output.RemoveRange(start, _output.Count - start);
        }
        else if (needsClip)
        {
            _output.Add(PopClip);
        }
    }

    private bool CoversCanvas(Vector2 size, Matrix3x2 world)
    {
        if (!Matrix3x2.Invert(world, out Matrix3x2 inverse))
        {
            return false;
        }
        const float Tolerance = 0.01f;
        foreach (Vector2 corner in _canvas.Points)
        {
            Vector2 local = Vector2.Transform(corner, inverse);
            if (local.X < -Tolerance || local.Y < -Tolerance || local.X > size.X + Tolerance || local.Y > size.Y + Tolerance)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Ends a range that started with an unfinished fade. One picture takes the opacity itself; several have to be
    /// drawn together first, so that they don't show through each other.
    /// </summary>
    private void FinishFade(int start, float opacity, DrawOperation push, DrawOperation last)
    {
        int contentStart = start + 1;
        if (_output.Count == contentStart)
        {
            _output.RemoveAt(start);
        }
        else if (opacity >= 1)
        {
            _output.RemoveAt(start);
        }
        else if (_output.Count == contentStart + 1)
        {
            _output[contentStart].Opacity *= opacity;
            _output.RemoveAt(start);
        }
        else
        {
            push.Opacity = opacity;
            _output.Add(last);
        }
    }

    /// <summary>
    /// Adds everything that comes before the content of a layer with masks. The masks apply in order: each one adds to,
    /// cuts from or intersects what the ones before it left.
    /// </summary>
    private void BeginMasks(LayerState state, int last, float time, Matrix3x2 world)
    {
        if (last < 0)
        {
            return;
        }
        LottieMask mask = state.Layer.Masks[last];
        if (TryGetClip(state.Layer, last, time, out Vector2 position, out Vector2 size))
        {
            DrawOperation clip = state.MaskClips[last];
            clip.ClipSize = size;
            clip.Transform = Matrix3x2.CreateTranslation(position) * world;
            _output.Add(clip);
            BeginMasks(state, last - 1, time, world);
            return;
        }
        if (mask.Mode != MaskMode.Add)
        {
            _output.Add(IsInverting(mask) ? PushInvertedMask : PushMask);
            AddMaskPath(state, last, time, world);
            _output.Add(ApplyMask);
            BeginMasks(state, last - 1, time, world);
            return;
        }
        _output.Add(PushMask);
        AddCoverage(state, last, time, world);
        _output.Add(ApplyMask);
    }

    // Each clip and mask of BeginMasks ends in reverse order, the first one last.
    private void EndMasks(LottieLayer layer, int last, float time)
    {
        int start = _output.Count;
        for (int i = last; i >= 0; i--)
        {
            _output.Add(TryGetClip(layer, i, time, out _, out _) ? PopClip : PopMask);
            if (layer.Masks[i].Mode == MaskMode.Add)
            {
                break;
            }
        }
        _output.Reverse(start, _output.Count - start);
    }

    // A mask costs two render targets and a clip none, so a mask that only keeps the inside of a rectangle is a clip.
    private static bool TryGetClip(LottieLayer layer, int index, float time, out Vector2 position, out Vector2 size)
    {
        LottieMask mask = layer.Masks[index];
        position = Vector2.Zero;
        size = Vector2.Zero;
        bool isKeepingInside = !IsInverting(mask) && (mask.Mode != MaskMode.Add || index == 0);
        return isKeepingInside
            && mask.Opacity.NumberAt(time) >= 100
            && mask.Path.At(time).TryGetRectangle(out position, out size);
    }

    // Draws, as solid white, the area that the masks up to and including one leave visible.
    private void AddCoverage(LayerState state, int last, float time, Matrix3x2 world)
    {
        LottieMask mask = state.Layer.Masks[last];
        if (mask.Mode == MaskMode.Add)
        {
            if (last > 0)
            {
                AddCoverage(state, last - 1, time, world);
            }
            if (mask.IsInverted)
            {
                _output.Add(PushInvertedMask);
                AddMaskPath(state, last, time, world);
                _output.Add(ApplyMask);
                AddMaskBackground(state, last);
                _output.Add(PopMask);
            }
            else
            {
                AddMaskPath(state, last, time, world);
            }
            return;
        }
        _output.Add(IsInverting(mask) ? PushInvertedMask : PushMask);
        AddMaskPath(state, last, time, world);
        _output.Add(ApplyMask);
        if (last > 0)
        {
            AddCoverage(state, last - 1, time, world);
        }
        else
        {
            AddMaskBackground(state, last);
        }
        _output.Add(PopMask);
    }

    // Cutting a mask away is the same as keeping what its inverse covers.
    private static bool IsInverting(LottieMask mask) => mask.Mode == MaskMode.Subtract != mask.IsInverted;

    private void AddMaskPath(LayerState state, int index, float time, Matrix3x2 world)
    {
        LottieMask mask = state.Layer.Masks[index];
        DrawOperation operation = state.MaskPaths[index];
        operation.Path.Clear();
        operation.Path.Add(mask.Path.At(time));
        operation.Transform = world;
        operation.Opacity = Math.Clamp(mask.Opacity.NumberAt(time) / 100f, 0f, 1f);
        _output.Add(operation);
    }

    private void AddMaskBackground(LayerState state, int index)
    {
        DrawOperation operation = state.MaskBackgrounds[index];
        if (operation.Path.Count == 0)
        {
            operation.Path.Add(_canvas);
        }
        _output.Add(operation);
    }

    // Walks a group from its top item down, listing what it draws top first. A paint covers every path above it in its
    // group and in the groups nested above it. Leaves the group's outlines in paths, for the paints outside it.
    private void AddGroup(
        LayerState state, ShapeItem[] items, float time, Matrix3x2 world, List<Contour[]> paths)
    {
        // A trim also applies to the paints above it, so the ones still to come are kept in _trims.
        int outerTrims = _trims.Count;
        for (int i = items.Length - 1; i >= 0; i--)
        {
            if (items[i] is TrimItem trim)
            {
                _trims.Add(trim);
            }
        }
        foreach (ShapeItem item in items)
        {
            switch (item)
            {
                case GeometryItem geometry:
                    paths.Add(geometry.At(time));
                    break;
                case TrimItem trim:
                    trim.Apply(paths, time);
                    _trims.RemoveAt(_trims.Count - 1);
                    break;
                case GroupItem group:
                    AddNestedGroup(state, group, time, world, paths);
                    break;
                case PaintItem paint:
                    AddPaint(state, paint, time, world, paths);
                    break;
            }
        }
        _trims.RemoveRange(outerTrims, _trims.Count - outerTrims);
    }

    private void AddNestedGroup(LayerState state, GroupItem group, float time, Matrix3x2 world, List<Contour[]> paths)
    {
        Matrix3x2 local = group.Transform?.MatrixAt(time) ?? Matrix3x2.Identity;
        float opacity = group.Transform?.OpacityAt(time) ?? 1;
        List<Contour[]> own = TakePathList();
        int start = _output.Count;
        // The list is top first here, so the end of the fade comes first.
        _output.Add(PopLayer);
        AddGroup(state, group.Items, time, local * world, own);
        if (opacity <= 0)
        {
            _output.RemoveRange(start, _output.Count - start);
        }
        else
        {
            DrawOperation push = state.Shapes[group.Index] ??= new DrawOperation(DrawOperationKind.PushLayer);
            FinishFade(start, opacity, push, push);
        }
        if (group.AreOutlinesUsedOutside)
        {
            foreach (Contour[] path in own)
            {
                paths.Add(Transform(path, local));
            }
        }
        ReturnPathList(own);
    }

    private static Contour[] Transform(Contour[] path, Matrix3x2 matrix)
    {
        if (matrix.IsIdentity)
        {
            return path;
        }
        Contour[] transformed = new Contour[path.Length];
        for (int i = 0; i < path.Length; i++)
        {
            transformed[i] = path[i].Transformed(matrix);
        }
        return transformed;
    }

    private void AddPaint(LayerState state, PaintItem paint, float time, Matrix3x2 world, List<Contour[]> paths)
    {
        float opacity = Math.Clamp(paint.Opacity.NumberAt(time) / 100f, 0f, 1f);
        float width = paint.Width?.NumberAt(time) ?? 0;
        if (opacity <= 0 || (paint.IsStroke && width <= 0))
        {
            return;
        }
        DrawOperation operation = state.Shapes[paint.Index]
            ??= new DrawOperation(paint.IsStroke ? DrawOperationKind.Stroke : DrawOperationKind.Fill);
        operation.Path.Clear();
        if (_trims.Count == 0)
        {
            AddOutlines(operation.Path, paths);
        }
        else
        {
            List<Contour[]> trimmed = TakePathList();
            trimmed.AddRange(paths);
            for (int i = _trims.Count - 1; i >= 0; i--)
            {
                _trims[i].Apply(trimmed, time);
            }
            AddOutlines(operation.Path, trimmed);
            ReturnPathList(trimmed);
        }
        if (operation.Path.Count == 0)
        {
            return;
        }
        operation.Transform = world;
        operation.Opacity = opacity;
        operation.Color = paint.ColorAt(time);
        operation.Gradient = paint.Gradient?.At(time);
        operation.IsEvenOdd = paint.IsEvenOdd;
        operation.StrokeWidth = width;
        operation.Cap = paint.Cap;
        operation.Join = paint.Join;
        operation.MiterLimit = paint.MiterLimit;
        operation.Dash = paint.DashAt(time);
        _output.Add(operation);
    }

    private static void AddOutlines(List<Contour> target, List<Contour[]> paths)
    {
        foreach (Contour[] path in paths)
        {
            foreach (Contour contour in path)
            {
                if (contour.Points.Length > 1)
                {
                    target.Add(contour);
                }
            }
        }
    }

    private List<Contour[]> TakePathList() =>
        _freePathLists.Count > 0 ? _freePathLists.Pop() : new List<Contour[]>();

    private void ReturnPathList(List<Contour[]> list)
    {
        list.Clear();
        _freePathLists.Push(list);
    }
}
