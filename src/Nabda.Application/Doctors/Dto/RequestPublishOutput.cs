using System.Collections.Generic;

namespace Nabda.Doctors.Dto;

public class RequestPublishOutput
{
    public bool Submitted { get; set; }

    public List<PublishRequirementDto> MissingRequirements { get; set; }
}

public class PublishRequirementDto
{
    public string Code { get; set; }

    /// <summary>In the language of the request.</summary>
    public string Text { get; set; }
}
