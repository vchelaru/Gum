using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// #9482: a move in a base element says which derived elements lost an instance order of their own.
/// </summary>
public class InheritedOrderNotesTests : BaseTestClass
{
    private readonly InheritanceSync _sync = new InheritanceSync();
    private readonly InheritedOrderNotes _sut = new InheritedOrderNotes();

    private ComponentSave AddCard(params string[] instances)
    {
        ComponentSave card = EditingTestProject.AddComponent(Project, "Card");
        foreach (string name in instances)
        {
            EditingTestProject.AddInstance(card, name, "Text");
        }
        return card;
    }

    private ComponentSave AddDerived(string name, string baseType, params string[] order)
    {
        ComponentSave derived = EditingTestProject.AddComponent(Project, name, baseType);
        _sync.ReplaceInheritedInstances(derived);
        SetOrder(derived, order);
        return derived;
    }

    private static void SetOrder(ElementSave element, params string[] order)
    {
        List<InstanceSave> ordered = order.Select(name => element.GetInstance(name)!).ToList();
        element.Instances.Clear();
        element.Instances.AddRange(ordered);
    }

    private IReadOnlyList<string> Reorder(ElementSave element, string moved, params string[] newOrder)
    {
        InstanceSave[] before = element.Instances.ToArray();
        SetOrder(element, newOrder);
        InstanceSave instance = element.GetInstance(moved)!;
        return _sut.SyncAndDescribe(instance, before, () => _sync.ReorderInstance(instance));
    }

    private static string[] Names(ElementSave element) => element.Instances.Select(item => item.Name).ToArray();

    [Fact]
    public void SyncAndDescribe_NamesEachElementThatLostItsOwnOrder_AndNoneThatFollowed()
    {
        ComponentSave card = AddCard("Back", "Middle", "Front");
        ComponentSave big = AddDerived("BigCard", "Card", "Front", "Back", "Middle");
        ComponentSave wide = AddDerived("WideCard", "Card", "Middle", "Front", "Back");
        ComponentSave following = AddDerived("PlainCard", "Card", "Back", "Middle", "Front");

        IReadOnlyList<string> notes = Reorder(card, "Front", "Back", "Front", "Middle");

        notes.ShouldBe(new[]
        {
            "\"BigCard\" had its own instance order. \"Front\" was moved to follow \"Card\".",
            "\"WideCard\" had its own instance order. \"Front\" was moved to follow \"Card\".",
        }, ignoreOrder: true);
        Names(big).ShouldBe(new[] { "Back", "Front", "Middle" });
        Names(wide).ShouldBe(new[] { "Middle", "Back", "Front" });
        Names(following).ShouldBe(new[] { "Back", "Front", "Middle" });
    }

    [Fact]
    public void SyncAndDescribe_WhenNothingMovedInTheDerivedElement_SaysNothing()
    {
        ComponentSave card = AddCard("Back", "Middle", "Front");
        ComponentSave big = AddDerived("BigCard", "Card", "Front", "Back", "Middle");

        Reorder(card, "Front", "Front", "Back", "Middle").ShouldBeEmpty();

        Names(big).ShouldBe(new[] { "Front", "Back", "Middle" });
    }

    [Fact]
    public void SyncAndDescribe_AfterTheBaseCameToMatchTheDerivedOrder_TreatsTheDerivedElementAsFollowing()
    {
        ComponentSave card = AddCard("Back", "Middle", "Front");
        ComponentSave big = AddDerived("BigCard", "Card", "Front", "Back", "Middle");
        Reorder(card, "Front", "Front", "Back", "Middle");

        Reorder(card, "Front", "Back", "Middle", "Front").ShouldBeEmpty();

        Names(big).ShouldBe(new[] { "Back", "Middle", "Front" });
    }

    [Fact]
    public void SyncAndDescribe_InstancesTheDerivedElementAdded_AreNotAnOrderOfItsOwn()
    {
        ComponentSave card = AddCard("Back", "Front");
        ComponentSave big = AddDerived("BigCard", "Card", "Back", "Front");
        InstanceSave own = EditingTestProject.AddInstance(big, "Own", "Text");
        big.Instances.Remove(own);
        big.Instances.Insert(1, own);

        Reorder(card, "Front", "Front", "Back").ShouldBeEmpty();

        Names(big).ShouldBe(new[] { "Front", "Back", "Own" });
    }

    [Fact]
    public void SyncAndDescribe_TwoLevels_ComparesEachWithTheElementTheMoveWasIn()
    {
        ComponentSave card = AddCard("Back", "Middle", "Front");
        ComponentSave big = AddDerived("BigCard", "Card", "Back", "Middle", "Front");
        // An instance the middle level added is inherited by the lowest one, but Card does not have it.
        EditingTestProject.AddInstance(big, "Badge", "Text");
        AddDerived("PlainHugeCard", "BigCard", "Badge", "Back", "Middle", "Front");
        ComponentSave huge = AddDerived("HugeCard", "BigCard", "Front", "Back", "Middle", "Badge");

        IReadOnlyList<string> notes = Reorder(card, "Front", "Back", "Front", "Middle");

        notes.ShouldBe(new[] { "\"HugeCard\" had its own instance order. \"Front\" was moved to follow \"Card\"." });
        Names(huge).ShouldBe(new[] { "Back", "Front", "Middle", "Badge" });
    }
}
