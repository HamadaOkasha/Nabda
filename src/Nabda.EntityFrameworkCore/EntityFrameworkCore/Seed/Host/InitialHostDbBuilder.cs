using Nabda.EntityFrameworkCore.Seed.Geography;

namespace Nabda.EntityFrameworkCore.Seed.Host;

public class InitialHostDbBuilder
{
    private readonly NabdaDbContext _context;

    private readonly string _initialAdminPassword;

    private readonly string _initialAdminUserName;

    public InitialHostDbBuilder(
        NabdaDbContext context, string initialAdminPassword, string initialAdminUserName = null)
    {
        _context = context;
        _initialAdminPassword = initialAdminPassword;
        _initialAdminUserName = initialAdminUserName;
    }

    public void Create()
    {
        new DefaultEditionCreator(_context).Create();
        new DefaultLanguagesCreator(_context).Create();
        new HostRoleAndUserCreator(_context, _initialAdminPassword, _initialAdminUserName).Create();
        new DefaultSettingsCreator(_context).Create();
        new DefaultSpecialtiesCreator(_context).Create();

        _context.SaveChanges();

        new GeographyImporter(_context).ImportAll();
    }
}
