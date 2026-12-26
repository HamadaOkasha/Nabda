namespace Nabda.Notifications;

public static class EmailAddresses
{
    /// <summary>For logs: keeps the first character and the domain.</summary>
    public static string Mask(string address)
    {
        var at = address?.LastIndexOf('@') ?? -1;

        return at > 0 ? $"{address[0]}***{address.Substring(at)}" : "***";
    }
}
