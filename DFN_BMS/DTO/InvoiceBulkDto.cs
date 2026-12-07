namespace DFN_BMS.DTO
{
    public class InvoiceBulkDto
    {
        public int CustomerId { get; set; }

        public int CreatedBy { get; set; }

        public List<InvoiceItemDto> Invoices { get; set; }
    }

    public class InvoiceItemDto
    {
        public string? InvoiceNo { get; set; }

        public string? PartNo { get; set; }

        public int Qty { get; set; }
    }
}
