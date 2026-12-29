using Abp.UI;

namespace Nabda.Medical;

/// <summary>Someone saved something else since the user, or the device, last saw it. Nothing was changed.</summary>
public class ChangedMeanwhileException : UserFriendlyException
{
    public ChangedMeanwhileException(string message)
        : base(message)
    {
    }
}
