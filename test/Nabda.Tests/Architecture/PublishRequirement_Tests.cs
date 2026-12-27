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
    /// From phase 5, publishing needs one published branch (D-03). This fails as soon as there is a branch entity
    /// and publishing does not ask for one.
    /// </summary>
    [Fact]
    public void Publishing_Should_Need_A_Branch_Once_There_Are_Branches()
    {
        var hasBranches = NabdaCode.Classes.Any(c => c.Name == "Branch" || c.Name == "DoctorBranch");
        var needsBranch = Enum.GetNames<PublishRequirement>().Contains("PublishedBranch");

        needsBranch.ShouldBe(hasBranches,
            "Add PublishRequirement.PublishedBranch, its check in DoctorApplicationManager and its texts.");
    }
}
