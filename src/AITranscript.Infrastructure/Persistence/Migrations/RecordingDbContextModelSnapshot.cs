using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AITranscript.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RecordingDbContext))]
public sealed class RecordingDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => InitialSessionLibrary.BuildInitialModel(modelBuilder);
}
