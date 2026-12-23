using Gum;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static MonoGameGum.Tests.Hot.LayerOrderProject;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// Random projects whose layers (bases, derived components, category states, containers) set the same few variables and
/// pick the same states, one random edit after another, and after each reload the tree against a fresh load (#9609).
/// </summary>
public class HotReloadLayerOrderSweepTests : BaseTestClass
{
    private const int ReloadsPerProject = 2;

    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void RandomEdits_AfterEachReload_MatchAFreshLoad()
    {
        LayerOrderProject.RegisterRuntimes();
        List<string> differences = new List<string>();

        for (int seed = 0; seed < SweepScale.Cases(400); seed++)
        {
            differences.AddRange(RunProject(seed));
        }

        differences.ShouldBeEmpty();
    }

    private static List<string> RunProject(int seed)
    {
        Random random = new Random(seed);
        List<Slot> slots = AllSlots();
        Dictionary<Slot, object> values = new Dictionary<Slot, object>();
        foreach (Slot slot in slots)
        {
            if (random.Next(100) < 22)
            {
                values[slot] = slot.NextValue(random);
            }
        }

        List<string> differences = new List<string>();
        GumProjectSave running = Build(values);
        GraphicalUiElement screen = Load(running);
        for (int reload = 0; reload < ReloadsPerProject; reload++)
        {
            List<string> edits = new List<string>();
            for (int i = random.Next(1, 4); i > 0; i--)
            {
                Slot slot = slots[random.Next(slots.Count)];
                object? before = values.TryGetValue(slot, out object? held) ? held : null;
                if (before != null && random.Next(2) == 0)
                {
                    values.Remove(slot);
                }
                else
                {
                    values[slot] = slot.NextValue(random);
                }
                edits.Add($"{slot}: {before ?? "unset"} -> {(values.TryGetValue(slot, out object? after) ? after : "unset")}");
            }

            GumProjectSave edited = Build(values);
            ObjectFinder.Self.GumProjectSave = running;
            GumHotReloadManager.ApplyDiff(new[] { screen }, edited, SystemManagers.Default, running);
            running = edited;

            Dictionary<string, string> hot = Read(screen);
            Dictionary<string, string> fresh = Read(Load(Build(values)));
            List<string> wrong = fresh.Where(pair => !hot.TryGetValue(pair.Key, out string? value) || value != pair.Value)
                .Select(pair => $"seed {seed} reload {reload} {pair.Key}: reload {hot.GetValueOrDefault(pair.Key)}, restart {pair.Value} ({string.Join("; ", edits)})")
                .ToList();
            if (wrong.Count > 0)
            {
                // What a wrong reload leaves would count again after the next one.
                differences.AddRange(wrong);
                break;
            }
        }
        return differences;
    }
}
