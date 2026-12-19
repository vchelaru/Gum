using Gum;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace GumAddOns.Tests;

/// <summary>
/// The packages' hooks run in <see cref="GumAddOnOrder"/> on the Initialize side (ShadowDusk, Shapes, KernSmith,
/// Expressions, DesignTokens) and in reverse on Uninitialize, whatever order their module initializers registered them in (#9366).
/// </summary>
public class AddOnHookOrderTests
{
    internal static int HandlerCount(string extensionsClassName) =>
        GumServiceEvents.DescribeHandlers().Count(line => line.Contains("." + extensionsClassName + "."));

    [Fact]
    public void ModuleInitializers_RegisterEveryPackagesHooks_InAddOnOrder_AndUninitializeInReverse()
    {
        GumServiceEvents.DescribeHandlers().Where(line => line.Contains("Extensions.") || line.Contains(".RuntimeDesignTokens.")).ShouldBe(new[]
        {
            "Initializing: Gum.GumServiceShapesExtensions.OnInitializing",
            "Initializing: Gum.GumServiceExpressionsExtensions.OnInitializing",
            "GraphicsDeviceReady: Gum.GumServiceShadowDuskExtensions.OnGraphicsDeviceReady",
            "GraphicsDeviceReady: Gum.GumServiceShapesExtensions.OnGraphicsDeviceReady",
            "GraphicsDeviceReady: Gum.GumServiceKernSmithExtensions.OnGraphicsDeviceReady",
            "ProjectLoading: GumRuntime.RuntimeDesignTokens.OnProjectLoading",
            "Uninitializing: GumRuntime.RuntimeDesignTokens.OnUninitializing",
            "Uninitializing: Gum.GumServiceKernSmithExtensions.OnUninitializing",
            "Uninitializing: Gum.GumServiceShapesExtensions.OnUninitializing",
            "Uninitializing: Gum.GumServiceShadowDuskExtensions.OnUninitializing",
        });
    }

    [Theory]
    [InlineData(new[] { GumAddOnOrder.ShadowDusk, GumAddOnOrder.Shapes, GumAddOnOrder.KernSmith, GumAddOnOrder.Expressions })]
    [InlineData(new[] { GumAddOnOrder.Expressions, GumAddOnOrder.KernSmith, GumAddOnOrder.Shapes, GumAddOnOrder.ShadowDusk })]
    [InlineData(new[] { GumAddOnOrder.KernSmith, GumAddOnOrder.ShadowDusk, GumAddOnOrder.Expressions, GumAddOnOrder.Shapes })]
    public void Raise_RunsHandlersInAddOnOrder_AndUninitializingInReverse_WhateverTheRegistrationOrder(int[] registrationOrder)
    {
        List<string> calls = new List<string>();
        List<Delegate> added = new List<Delegate>();
        try
        {
            foreach (int order in registrationOrder)
            {
                Action<IGumService> initializing = _ => calls.Add("Initializing " + order);
                Action<IGumService> deviceReady = _ => calls.Add("GraphicsDeviceReady " + order);
                Action<IGumService, bool> uninitializing = (_, _) => calls.Add("Uninitializing " + order);
                GumServiceEvents.AddInitializing(order, initializing);
                GumServiceEvents.AddGraphicsDeviceReady(order, deviceReady);
                GumServiceEvents.AddUninitializing(order, uninitializing);
                added.AddRange(new Delegate[] { initializing, deviceReady, uninitializing });
            }
            // Not a GumService, so the packages' own handlers, which act only on a GumService, do nothing.
            IGumService service = new StubGumService();
            GumServiceEvents.RaiseInitializing(service);
            GumServiceEvents.RaiseGraphicsDeviceReady(service);
            GumServiceEvents.RaiseUninitializing(service, isLastService: false);
        }
        finally
        {
            foreach (Delegate handler in added)
            {
                GumServiceEvents.Remove(handler);
            }
        }

        int[] ascending = { GumAddOnOrder.ShadowDusk, GumAddOnOrder.Shapes, GumAddOnOrder.KernSmith, GumAddOnOrder.Expressions };
        calls.ShouldBe(
            ascending.Select(order => "Initializing " + order)
                .Concat(ascending.Select(order => "GraphicsDeviceReady " + order))
                .Concat(ascending.Reverse().Select(order => "Uninitializing " + order)));
    }

    // Not a GumService. Every member the hooks could call throws, so a package handler that touched it would fail the test.
    private sealed class StubGumService : IGumService
    {
        public void Initialize() => throw new NotSupportedException();
        public void Initialize(string gumProjectFile) => throw new NotSupportedException();
        public bool IsInitialized => throw new NotSupportedException();
        public IRenderer Renderer => throw new NotSupportedException();
        public Gum.Wireframe.ICursor Cursor => throw new NotSupportedException();
        public float CanvasWidth { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public float CanvasHeight { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public void Draw() => throw new NotSupportedException();
        public Gum.Wireframe.InteractiveGue Root => throw new NotSupportedException();
        public Gum.Threading.DeferredActionQueue DeferredQueue => throw new NotSupportedException();
        public float? GameTime => throw new NotSupportedException();
        public Gum.Forms.Controls.INativeTextInput? NativeTextInput => throw new NotSupportedException();
        public Gum.Forms.Controls.IGumClipboard? Clipboard => throw new NotSupportedException();
        public IRenderable CreateSpriteRenderable() => throw new NotSupportedException();
    }
}
