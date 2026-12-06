using Domain;
using Microsoft.EntityFrameworkCore;
using Web.ExternalApis.Awattar.Dtos;

namespace TestProject.Helpers;

public static class TestDb
{
    static TestDb()
    {
        MappingConfig.RegisterMappings();
    }

    public static WattWindowDbContext Create()
    {
        var options = new DbContextOptionsBuilder<WattWindowDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new WattWindowDbContext(options);
    }
}
