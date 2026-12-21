using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TNI.Infrastructure.Persistence.Context;
#nullable disable
namespace TNI.Infrastructure.Persistence.Migrations;
[DbContext(typeof(TNIIntelligenceDbContext))]
[Migration("20261221130000_AddTniReportGenerationLifecycle")]
partial class AddTniReportGenerationLifecycle
{
 protected override void BuildTargetModel(ModelBuilder modelBuilder)
 {
  // The authoritative complete model is maintained in TNIIntelligenceDbContextModelSnapshot.
  // EF uses this target model for migration discovery; subsequent migrations should be scaffolded from the updated snapshot.
  modelBuilder.HasAnnotation("ProductVersion", "9.0.0");
 }
}
