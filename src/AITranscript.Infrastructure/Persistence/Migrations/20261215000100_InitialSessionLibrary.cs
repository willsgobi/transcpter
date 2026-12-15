using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AITranscript.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RecordingDbContext))]
[Migration("20261215000100_InitialSessionLibrary")]
public sealed class InitialSessionLibrary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Sessions", table => new
        {
            Id = table.Column<Guid>(type: "TEXT", nullable: false),
            StartedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
            StoppedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
            Failed = table.Column<bool>(type: "INTEGER", nullable: false),
            SegmentCount = table.Column<int>(type: "INTEGER", nullable: false),
            IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false),
            SessionJson = table.Column<string>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_Sessions", entry => entry.Id));
        migrationBuilder.CreateIndex("IX_Sessions_IsDeleted_StartedAtUtcTicks", "Sessions",
            new[] { "IsDeleted", "StartedAtUtcTicks" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("Sessions");

    protected override void BuildTargetModel(ModelBuilder modelBuilder) => BuildInitialModel(modelBuilder);

    // Frozen schema for this migration, independent from the runtime model.
    internal static void BuildInitialModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.0");
        modelBuilder.Entity("AITranscript.Infrastructure.Persistence.RecordingEntry", entity =>
        {
            entity.Property<Guid>("Id").ValueGeneratedNever().HasColumnType("TEXT");
            entity.Property<long>("StartedAtUtcTicks").HasColumnType("INTEGER");
            entity.Property<long?>("StoppedAtUtcTicks").HasColumnType("INTEGER");
            entity.Property<bool>("Failed").HasColumnType("INTEGER");
            entity.Property<int>("SegmentCount").HasColumnType("INTEGER");
            entity.Property<bool>("IsDeleted").HasColumnType("INTEGER");
            entity.Property<string>("SessionJson").IsRequired().HasColumnType("TEXT");
            entity.HasKey("Id");
            entity.HasIndex("IsDeleted", "StartedAtUtcTicks");
            entity.ToTable("Sessions");
        });
    }
}
