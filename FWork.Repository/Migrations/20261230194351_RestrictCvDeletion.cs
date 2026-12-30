using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FWork.Repository.Migrations
{
    /// <inheritdoc />
    public partial class RestrictCvDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Application_Cv_cv_id",
                table: "Application");

            migrationBuilder.AddForeignKey(
                name: "FK_Application_Cv_cv_id",
                table: "Application",
                column: "cv_id",
                principalTable: "Cv",
                principalColumn: "cv_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Application_Cv_cv_id",
                table: "Application");

            migrationBuilder.AddForeignKey(
                name: "FK_Application_Cv_cv_id",
                table: "Application",
                column: "cv_id",
                principalTable: "Cv",
                principalColumn: "cv_id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
