using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LacVietGenealogy.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCareerTypeAndProfileMasterData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "MemberCareers",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "work")
                .Annotation("MySql:CharSet", "utf8mb4");

            // Danh mục dùng chung: chèn nếu chưa có (DbSeeder chỉ chạy ở Development).
            var masterData = new (string Key, string TypeName, string Name, string Value)[]
            {
                ("GENDER", "Giới tính", "Nam", "0"),
                ("GENDER", "Giới tính", "Nữ", "1"),
                ("GENDER", "Giới tính", "Khác", "2"),
                ("REPEAT", "Kiểu lặp lại", "Không lặp lại", "0"),
                ("REPEAT", "Kiểu lặp lại", "Hàng tháng", "1"),
                ("REPEAT", "Kiểu lặp lại", "Hàng năm", "2"),
                ("CALENDAR", "Loại lịch", "Lịch dương", "0"),
                ("CALENDAR", "Loại lịch", "Lịch âm", "1"),
                ("EVT_STATUS", "Trạng thái sự kiện", "Sắp diễn ra", "upcoming"),
                ("EVT_STATUS", "Trạng thái sự kiện", "Đã diễn ra", "past"),
                ("REL_TYPE", "Loại quan hệ", "Cha/mẹ - con", "parent_child"),
                ("REL_TYPE", "Loại quan hệ", "Con nuôi", "adopted_child"),
                ("REL_TYPE", "Loại quan hệ", "Vợ/chồng", "spouse"),
                ("LIVE_STAT", "Trạng thái thành viên", "Còn sống", "alive"),
                ("LIVE_STAT", "Trạng thái thành viên", "Đã mất", "deceased"),
                ("VISIBILITY", "Chế độ hiển thị", "Công khai", "public"),
                ("VISIBILITY", "Chế độ hiển thị", "Không công khai", "private"),
                ("SOCIAL", "Mạng xã hội", "Facebook", "facebook"),
                ("SOCIAL", "Mạng xã hội", "Zalo", "zalo"),
                ("SOCIAL", "Mạng xã hội", "TikTok", "tiktok"),
                ("SOCIAL", "Mạng xã hội", "YouTube", "youtube"),
                ("SOCIAL", "Mạng xã hội", "Instagram", "instagram"),
                ("SOCIAL", "Mạng xã hội", "LinkedIn", "linkedin"),
                ("SOCIAL", "Mạng xã hội", "Website", "website"),
                ("SOCIAL", "Mạng xã hội", "Khác", "other"),
                ("CAREER", "Loại mốc sự nghiệp", "Sự kiện", "event"),
                ("CAREER", "Loại mốc sự nghiệp", "Giáo dục", "education"),
                ("CAREER", "Loại mốc sự nghiệp", "Nghề nghiệp", "work")
            };
            foreach (var item in masterData)
            {
                migrationBuilder.Sql(
                    "INSERT INTO `master_data` (`DataKey`, `TypeName`, `Name`, `DataValue`, `created_at`, `updated_at`) " +
                    $"SELECT '{item.Key}', '{item.TypeName}', '{item.Name}', '{item.Value}', UTC_TIMESTAMP(), UTC_TIMESTAMP() FROM DUAL " +
                    $"WHERE NOT EXISTS (SELECT 1 FROM `master_data` WHERE `DataKey` = '{item.Key}' AND `DataValue` = '{item.Value}');");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Type",
                table: "MemberCareers");
        }
    }
}
