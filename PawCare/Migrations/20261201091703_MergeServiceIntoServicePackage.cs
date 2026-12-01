using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PawCare.Migrations
{
    /// <inheritdoc />
    public partial class MergeServiceIntoServicePackage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Remove the old Services table
            migrationBuilder.DropTable(
                name: "Services");

            migrationBuilder.RenameColumn(
                name: "ServiceType",
                table: "ServicePackages",
                newName: "Name");

            migrationBuilder.RenameColumn(
                name: "TimeAmount",
                table: "ServicePackages",
                newName: "Duration");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "ServicePackages",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CategoryId",
                table: "ServicePackages",
                type: "nvarchar(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM Categories WHERE Id = 'C001')
                    INSERT INTO Categories (Id, Name) VALUES ('C001', 'Grooming')");

            migrationBuilder.Sql(
                "UPDATE ServicePackages SET CategoryId = 'C001' WHERE CategoryId IS NULL");

            migrationBuilder.AlterColumn<string>(
                name: "CategoryId",
                table: "ServicePackages",
                type: "nvarchar(4)",
                maxLength: 4,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(4)",
                oldMaxLength: 4,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServicePackages_CategoryId",
                table: "ServicePackages",
                column: "CategoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_ServicePackages_Categories_CategoryId",
                table: "ServicePackages",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ServicePackages_Categories_CategoryId",
                table: "ServicePackages");

            migrationBuilder.DropIndex(
                name: "IX_ServicePackages_CategoryId",
                table: "ServicePackages");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "ServicePackages");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "ServicePackages");

            migrationBuilder.RenameColumn(
                name: "Name",
                table: "ServicePackages",
                newName: "ServiceType");

            migrationBuilder.RenameColumn(
                name: "Duration",
                table: "ServicePackages",
                newName: "TimeAmount");

            migrationBuilder.CreateTable(
                name: "Services",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Price = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Duration = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Services", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Services_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Services_CategoryId",
                table: "Services",
                column: "CategoryId");
        }
    }
}
