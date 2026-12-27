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

        foreach (var name in Enum.GetNames<DoctorMessage>())
        {
            texts.ShouldContain($"name=\"DoctorMessage_{name}\"");
        }

        foreach (var name in Enum.GetNames<DocumentType>())
        {
            texts.ShouldContain($"name=\"DocumentType_{name}\"");
        }
    }
}
