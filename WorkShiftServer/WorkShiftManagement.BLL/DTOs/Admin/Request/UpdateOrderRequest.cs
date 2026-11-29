using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Admin.Request;

public class UpdateOrderRequest
{
    [Required]
    [MinLength(1, ErrorMessage = "Order must contain at least one item.")]
    public List<UpdateOrderItemRequest> Items { get; set; } = [];

    [StringLength(500, ErrorMessage = "Order note cannot exceed 500 characters.")]
    public string? Note { get; set; }
}

public class UpdateOrderItemRequest
{
    public int? OrderItemId { get; set; }

    [Required]
    public int ProductId { get; set; }

    [Required]
    [Range(1, 999999, ErrorMessage = "Quantity must be between 1 and 999,999.")]
    public int Quantity { get; set; }

    [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "Discount amount must be between 0 and 9,999,999,999,999,999.99.")]
    public decimal DiscountAmount { get; set; } = 0;

    [StringLength(500, ErrorMessage = "Item note cannot exceed 500 characters.")]
    public string? Note { get; set; }
}