using DFN_BMS.Models;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;

namespace DFN_BMS.DB
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
        public DbSet<UserMaster> UserMasters { get; set; }
        public DbSet<DepartmentMaster> DepartmentMasters { get; set; }
        public DbSet<UserPrivilege> UserPrivileges { get; set; }
        public DbSet<CustomerMaster> CustomerMasters { get; set; }
        public DbSet<PartScanHeader> PartScanHeader { get; set; }
        public DbSet<PartScanDetail> PartScanDetails { get; set; }
        public DbSet<Report> Reports { get; set; }
        public DbSet<GateExit> GateExit { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<ErrorLog> ErrorLogs { get; set; }
        public DbSet<MailSettings> MAIL_SETTINGS { get; set; }
        public DbSet<PartScanSerial> PartScanSerials { get; set; }
    }
}
