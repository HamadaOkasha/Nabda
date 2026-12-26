using Nabda.EntityFrameworkCore.Seed.Geography;

namespace Nabda.EntityFrameworkCore.Seed.Host;

public class InitialHostDbBuilder
{
    private readonly NabdaDbContext _context;

    private readonly string _initialAdminPassword;

    public InitialHostDbBuilder(NabdaDbContext context, string initialAdminPassword)
    {
        _context = context;
        _initialAdminPassword = initialAdminPassword;
    }

    public void Create()
    {
        new DefaultEditionCreator(_context).Create();
        new DefaultLanguagesCreator(_context).Create();
        new HostRoleAndUserCreator(_context, _initialAdminPassword).Create();
        new DefaultSettingsCreator(_context).Create();
        new DefaultSpecialtiesCreator(_context).Create();

        _context.SaveChanges();

        new GeographyImporter(_context).ImportAll();
    }
}
