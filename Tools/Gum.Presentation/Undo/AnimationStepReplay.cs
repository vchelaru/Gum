using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.StateAnimation.SaveClasses;
using ToolsUtilities;

namespace Gum.Undo;

/// <summary>
/// Undoes or redoes the animation changes of a step whose animation file changed on disk since, one animation at a time, so
/// an animation changed on disk stays as it is in the file. Its keyframes still follow what the step renames (a state, a category, an instance, an
/// animation), or they would name something the element no longer has.
/// </summary>
public class AnimationStepReplay
{
    private readonly UndoSnapshot _from;
    private readonly UndoSnapshot _to;
    private readonly Dictionary<string, string> _states = new Dictionary<string, string>();
    private readonly (string From, string To)? _instance;
    private readonly List<(string From, string To)> _animations;

    /// <param name="step">The step.</param>
    /// <param name="isUndo">Whether the step is undone, not redone.</param>
    public AnimationStepReplay(HistoryAction step, bool isUndo)
    {
        _from = (isUndo ? step.RedoState : step.UndoState)!;
        _to = (isUndo ? step.UndoState : step.RedoState)!;
        FindRenamedStates();
        _instance = FindRename(_from.Element.Instances, _to.Element.Instances, instance => instance.Name,
            (was, now) => was.BaseType == now.BaseType);
        List<CrossElementAnimationRename> renames = step.AnimationRenames ?? new List<CrossElementAnimationRename>();
        _animations = isUndo
            ? Enumerable.Reverse(renames).Select(rename => (rename.NewName, rename.OldName)).ToList()
            : renames.Select(rename => (rename.OldName, rename.NewName)).ToList();
    }

    /// <summary>Whether the step changed the animations or renamed something a keyframe can name.</summary>
    public bool ChangesAnimations => _to.Animations != null || _states.Count > 0 || _instance != null || _animations.Count > 0;

    /// <summary>
    /// Whether each animation of <paramref name="current"/> can be told from the others. Not when two share a name, unless
    /// the animations are exactly what the step left or the step changed none.
    /// </summary>
    public bool CanMatch(ElementAnimationsSave current) =>
        _to.Animations == null || AreEqual(_from.Animations!, current) ||
        new[] { _from.Animations!, _to.Animations, current }.All(save => save.Animations.DistinctBy(animation => animation.Name).Count() == save.Animations.Count);

    /// <summary>Whether <paramref name="current"/> is already what the step restores, or the step changed no animations.</summary>
    public bool IsDone(ElementAnimationsSave current) => _to.Animations == null || AreEqual(_to.Animations, current);

    /// <summary>The animations to save.</summary>
    /// <param name="current">The element's animations now.</param>
    /// <param name="keptFromDisk">The animations the step changed that stay as the file has them.</param>
    /// <returns>Null when nothing changes.</returns>
    public ElementAnimationsSave? Apply(ElementAnimationsSave current, out List<string> keptFromDisk)
    {
        keptFromDisk = new List<string>();
        ElementAnimationsSave now = FileManager.CloneSaveObject(current);
        // A snapshot without animations is one of a step that changed none.
        ElementAnimationsSave from = FileManager.CloneSaveObject(_from.Animations ?? current);
        ElementAnimationsSave? to = _to.Animations == null ? null : FileManager.CloneSaveObject(_to.Animations);
        if (to != null && FileManager.AreSaveObjectsEqual(to, now))
        {
            return null;
        }
        if (to != null && FileManager.AreSaveObjectsEqual(from, now))
        {
            return to;
        }

        FollowRenames(now);
        if (to != null)
        {
            FollowRenames(from);
            List<AnimationSave> result = new List<AnimationSave>();
            foreach (AnimationSave animation in now.Animations)
            {
                AnimationSave? was = Find(from, animation.Name);
                AnimationSave? restored = Find(to, animation.Name);
                if (was == null || !FileManager.AreSaveObjectsEqual(was, animation))
                {
                    result.Add(animation);
                    if (IsChanged(was, restored) && IsChanged(animation, restored))
                    {
                        keptFromDisk.Add(animation.Name);
                    }
                }
                else if (restored != null)
                {
                    result.Add(restored);
                }
            }
            for (int i = 0; i < to.Animations.Count; i++)
            {
                AnimationSave restored = to.Animations[i];
                if (Find(now, restored.Name) != null)
                {
                    continue;
                }
                AnimationSave? was = Find(from, restored.Name);
                if (was == null)
                {
                    result.Insert(Math.Min(i, result.Count), restored);
                }
                else if (IsChanged(was, restored))
                {
                    keptFromDisk.Add(restored.Name);
                }
            }
            now.Animations = result;
        }
        return AreEqual(now, current) ? null : now;
    }

    private static bool AreEqual(ElementAnimationsSave first, ElementAnimationsSave second) =>
        FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(first), FileManager.CloneSaveObject(second));

    private static AnimationSave? Find(ElementAnimationsSave animations, string name) =>
        animations.Animations.FirstOrDefault(animation => animation.Name == name);

    private static bool IsChanged(AnimationSave? was, AnimationSave? restored) =>
        was == null || restored == null ? was != restored : !FileManager.AreSaveObjectsEqual(was, restored);

    private void FollowRenames(ElementAnimationsSave animations)
    {
        foreach (AnimationSave animation in animations.Animations)
        {
            animation.Name = FollowAnimationRenames(animation.Name);
            foreach (AnimatedStateSave keyframe in animation.States)
            {
                keyframe.StateName = _states.GetValueOrDefault(keyframe.StateName ?? "", keyframe.StateName!);
            }
            foreach (AnimationReferenceSave played in animation.Animations)
            {
                if (played.SourceObject == null)
                {
                    played.Name = FollowAnimationRenames(played.Name);
                }
                else if (played.SourceObject == _instance?.From)
                {
                    played.Name = $"{_instance.Value.To}.{played.RootName}";
                }
            }
        }
    }

    private string FollowAnimationRenames(string name) =>
        _animations.Aggregate(name, (current, rename) => current == rename.From ? rename.To : current);

    // Keyframes name a state as Category/State, or State when it has no category.
    private void FindRenamedStates()
    {
        List<StateSaveCategory>? from = _from.Element.Categories;
        List<StateSaveCategory>? to = _to.Element.Categories;
        (string From, string To)? category = FindRename(from, to, item => item.Name,
            (was, now) => was.States.Select(state => state.Name).ToHashSet().SetEquals(now.States.Select(state => state.Name)));
        if (category is { } renamed)
        {
            foreach (StateSave state in from!.First(item => item.Name == renamed.From).States)
            {
                _states[$"{renamed.From}/{state.Name}"] = $"{renamed.To}/{state.Name}";
            }
        }
        // A state moved to another category is no rename: the tool leaves its keyframes as they are.
        foreach (StateSaveCategory was in from ?? new List<StateSaveCategory>())
        {
            if (FindRename(was.States, to?.FirstOrDefault(item => item.Name == was.Name)?.States, state => state.Name, (_, _) => true) is { } state)
            {
                _states[$"{was.Name}/{state.From}"] = $"{was.Name}/{state.To}";
            }
        }
        if (FindRename(_from.Element.States, _to.Element.States, state => state.Name, (_, _) => true) is { } uncategorized)
        {
            _states[uncategorized.From] = uncategorized.To;
        }
    }

    // The one item whose name the step replaced by a new one. Null when there is no such item, or when the snapshots hold no
    // items because the step changed none.
    private static (string From, string To)? FindRename<T>(IReadOnlyCollection<T>? from, IReadOnlyCollection<T>? to,
        Func<T, string> getName, Func<T, T, bool> isSame)
    {
        if (from == null || to == null || from.Count != to.Count)
        {
            return null;
        }
        List<T> gone = from.ExceptBy(to.Select(getName), getName).ToList();
        List<T> added = to.ExceptBy(from.Select(getName), getName).ToList();
        return gone.Count == 1 && added.Count == 1 && isSame(gone[0], added[0]) ? (getName(gone[0]), getName(added[0])) : null;
    }
}
