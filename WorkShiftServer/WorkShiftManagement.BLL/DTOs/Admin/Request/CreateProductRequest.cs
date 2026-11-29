using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace WorkShiftManagement.BLL.DTOs.Admin.Request;

public class CreateProductRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Category is required.")]
    public int CategoryId { get; set; }

    [Required(ErrorMessage = "Product code is required.")]
    [StringLength(50, ErrorMessage = "Product code cannot exceed 50 characters.")]
    public string ProductCode { get; set; } = null!;

    [Required(ErrorMessage = "Product name is required.")]
    [StringLength(150, ErrorMessage = "Product name cannot exceed 150 characters.")]
    public string ProductName { get; set; } = null!;

    [Range(typeof(decimal), "1000", "9999999999999999.99", ErrorMessage = "Price must be between 1,000 and 9,999,999,999,999,999.99 VND.")]
    public decimal Price { get; set; }

    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    public string? Description { get; set; }

    [StringLength(500, ErrorMessage = "Image URL cannot exceed 500 characters.")]
    public string? ImageUrl { get; set; }

    public IFormFile? ImageFile { get; set; }
}
