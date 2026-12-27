using Nabda.Doctors;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Nabda.Tests.Architecture;

public class PublishRequirement_Tests
{
    [Theory]
    [InlineData("Nabda.xml")]
    [InlineData("Nabda-ar.xml")]
    public void Every_Requirement_Should_Have_A_Text(string file)
    {
        var texts = File.ReadAllText(Path.Combine(NabdaCode.Root, "src", "Nabda.Core", "Localization", "SourceFiles", file));

        foreach (var name in Enum.GetNames<PublishRequirement>())
        {
            texts.ShouldContain($"name=\"PublishRequirement_{name}\"");
        }
    }

    /// <summary>
    /// Publishing needs one published branch (D-03). Until there are branches a stand-in answers "none"; this fails
    /// as soon as there is a branch entity and the stand-in is still there.
    /// </summary>
    [Fact]
    public void The_Branch_Stand_In_Should_Go_Once_There_Are_Branches()
    {
        var hasBranches = NabdaCode.Classes.Any(c => c.Name == "Branch" || c.Name == "DoctorBranch");
        var hasStandIn = NabdaCode.Classes.Any(c => c.Name == nameof(NoPublishedBranchCheck));

        hasStandIn.ShouldBe(!hasBranches,
            "Let BranchManager implement IPublishedBranchCheck and delete NoPublishedBranchCheck.");
    }
}
