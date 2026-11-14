using GearShare.Admin.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class ModelTests
{
    [Fact]
    public void Existing_migrations_match_current_model()
    {
        using var db = new ApplicationDbContext(SqlFixture.Options(
            "Server=localhost;Database=unused;Integrated Security=true;TrustServerCertificate=true"));
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot, designTime: true);
        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(initialized.GetRelationalModel(),
            db.GetService<IDesignTimeModel>().Model.GetRelationalModel());
        var sql = db.GetService<IMigrationsSqlGenerator>().Generate(differences);
        Assert.True(differences.Count == 0, string.Join("\n", sql.Select(x => x.CommandText)));
    }
}
