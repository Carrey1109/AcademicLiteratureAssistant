using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AcademicLiteratureAssistant.Migrations
{
    /// <inheritdoc />
    public partial class AddNestedChatFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParentFolderId",
                table: "ChatFolders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatFolders_ParentFolderId",
                table: "ChatFolders",
                column: "ParentFolderId");

            migrationBuilder.AddForeignKey(
                name: "FK_ChatFolders_ChatFolders_ParentFolderId",
                table: "ChatFolders",
                column: "ParentFolderId",
                principalTable: "ChatFolders",
                principalColumn: "FolderId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChatFolders_ChatFolders_ParentFolderId",
                table: "ChatFolders");

            migrationBuilder.DropIndex(
                name: "IX_ChatFolders_ParentFolderId",
                table: "ChatFolders");

            migrationBuilder.DropColumn(
                name: "ParentFolderId",
                table: "ChatFolders");
        }
    }
}
