using System.ComponentModel.DataAnnotations;
using BulguPortal.Models;

namespace BulguPortal.Pages.Findings;

/// <summary>Yeni bulgu ve düzenleme formlarının ortak alanları.</summary>
public class FindingInput
{
    [Required(ErrorMessage = "Başlık zorunludur.")]
    [StringLength(200, ErrorMessage = "Başlık en fazla 200 karakter olabilir.")]
    [Display(Name = "Başlık")]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "Açıklama zorunludur.")]
    [StringLength(4000, ErrorMessage = "Açıklama en fazla 4000 karakter olabilir.")]
    [Display(Name = "Açıklama")]
    public string Description { get; set; } = "";

    [Required(ErrorMessage = "Birim seçin.")]
    [Display(Name = "Birim")]
    public string Unit { get; set; } = "";

    [Display(Name = "Risk")]
    public RiskLevel Risk { get; set; } = RiskLevel.Orta;

    [Required(ErrorMessage = "Termin tarihi zorunludur.")]
    [Display(Name = "Termin")]
    public DateOnly? DueDate { get; set; }

    [Display(Name = "Sorumlu")]
    public string? AssigneeUserName { get; set; }
}
