using System.Collections.Generic;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApHintSearchTests
{
    private static ApHintSearch Search(params string[] names)
    {
        var search = new ApHintSearch();
        search.SetCandidates(names);
        return search;
    }

    [TestMethod]
    public void SubstringMatchIsCaseInsensitive()
    {
        var search = Search("Character: Noel Vermillion", "Character: Ragna the Bloodedge");

        search.SetQuery("noe");
        CollectionAssert.AreEqual(
            new[] { "Character: Noel Vermillion" },
            new List<string>(search.Proposals));

        search.SetQuery("NOE");
        Assert.AreEqual("Character: Noel Vermillion", search.Selected);
    }

    [TestMethod]
    public void EmptyQueryHasNoProposals()
    {
        var search = Search("A", "B");
        search.SetQuery("A");
        Assert.AreEqual(1, search.Proposals.Count);

        search.SetQuery("   ");
        Assert.AreEqual(0, search.Proposals.Count);
        Assert.IsNull(search.Selected);
    }

    [TestMethod]
    public void ProposalsAreCappedAtFive()
    {
        var names = new List<string>();
        for (var index = 0; index < 12; index++)
            names.Add("Noel " + index);

        var search = new ApHintSearch();
        search.SetCandidates(names);
        search.SetQuery("Noel");

        Assert.AreEqual(ApHintSearch.MaxProposals, search.Proposals.Count);
    }

    [TestMethod]
    public void SelectionIsClamped()
    {
        var search = Search("Noel A", "Noel B", "Noel C");
        search.SetQuery("Noel");

        search.Move(99);
        Assert.AreEqual(2, search.Selection);
        Assert.AreEqual("Noel C", search.Selected);

        search.Move(-99);
        Assert.AreEqual(0, search.Selection);
        Assert.AreEqual("Noel A", search.Selected);
    }

    [TestMethod]
    public void QueryChangeResetsTheSelection()
    {
        var search = Search("Noel A", "Noel B", "Ragna");
        search.SetQuery("Noel");
        search.Move(1);
        Assert.AreEqual(1, search.Selection);

        search.SetQuery("N");
        Assert.AreEqual(0, search.Selection);
    }

    [TestMethod]
    public void NoMatchProducesNoProposal()
    {
        var search = Search("Noel", "Ragna");
        search.SetQuery("zzz");

        Assert.AreEqual(0, search.Proposals.Count);
        Assert.IsFalse(search.HasProposals);
        Assert.IsNull(search.Selected);
    }

    [TestMethod]
    public void ClearResetsQueryAndSelection()
    {
        var search = Search("Noel", "Ragna");
        search.SetQuery("Noel");
        search.Move(1);

        search.Clear();

        Assert.AreEqual(string.Empty, search.Query);
        Assert.AreEqual(0, search.Selection);
        Assert.AreEqual(0, search.Proposals.Count);
    }

    [TestMethod]
    public void DuplicateCandidatesAreCollapsed()
    {
        var search = Search("Noel", "noel", " Noel ");
        search.SetQuery("noel");

        Assert.AreEqual(1, search.Proposals.Count);
    }

    [TestMethod]
    public void StatusLabelsCoverTheFivePocStates()
    {
        Assert.AreEqual("hint.status.found", ApHintLabels.TextKey(ApHintStatus.Unspecified, found: true));
        Assert.AreEqual("hint.status.priority", ApHintLabels.TextKey(ApHintStatus.Priority, found: false));
        Assert.AreEqual("hint.status.avoid", ApHintLabels.TextKey(ApHintStatus.Avoid, found: false));
        Assert.AreEqual("hint.status.no_priority", ApHintLabels.TextKey(ApHintStatus.NoPriority, found: false));
        Assert.AreEqual("hint.status.not_found", ApHintLabels.TextKey(ApHintStatus.Unspecified, found: false));
    }

    [TestMethod]
    public void StatusColoursMatchThePocPalette()
    {
        Assert.AreEqual("#6BE08A", ApHintLabels.Accent(ApHintStatus.Unspecified, found: true));
        Assert.AreEqual("#FFD75E", ApHintLabels.Accent(ApHintStatus.Priority, found: false));
        Assert.AreEqual("#FF6B6B", ApHintLabels.Accent(ApHintStatus.Avoid, found: false));
        Assert.AreEqual("#9AA3B2", ApHintLabels.Accent(ApHintStatus.Unspecified, found: false));
    }
}
