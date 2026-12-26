using Microsoft.EntityFrameworkCore;
using Nabda.Specialties;
using Nabda.Text;
using System.Linq;

namespace Nabda.EntityFrameworkCore.Seed.Host;

/// <summary>Adds the starting list to an empty table only, so that admins' changes are never overwritten.</summary>
public class DefaultSpecialtiesCreator
{
    private static readonly (string Ar, string En)[] Specialties =
    {
        ("باطنة", "Internal Medicine"),
        ("أطفال", "Pediatrics"),
        ("نساء وتوليد", "Obstetrics and Gynecology"),
        ("عظام", "Orthopedics"),
        ("جلدية", "Dermatology"),
        ("أسنان", "Dentistry"),
        ("قلب وأوعية دموية", "Cardiology"),
        ("مخ وأعصاب", "Neurology"),
        ("أنف وأذن وحنجرة", "Ear, Nose and Throat"),
        ("عيون", "Ophthalmology"),
        ("جراحة عامة", "General Surgery"),
        ("مسالك بولية", "Urology"),
        ("صدر وجهاز تنفسي", "Pulmonology"),
        ("جهاز هضمي وكبد", "Gastroenterology and Hepatology"),
        ("سكر وغدد صماء", "Diabetes and Endocrinology"),
        ("كلى", "Nephrology"),
        ("روماتيزم ومفاصل", "Rheumatology"),
        ("أورام", "Oncology"),
        ("أمراض الدم", "Hematology"),
        ("طب نفسي", "Psychiatry"),
        ("جراحة مخ وأعصاب", "Neurosurgery"),
        ("جراحة أطفال", "Pediatric Surgery"),
        ("جراحة تجميل", "Plastic Surgery"),
        ("جراحة أوعية دموية", "Vascular Surgery"),
        ("علاج طبيعي", "Physiotherapy"),
        ("تغذية علاجية", "Clinical Nutrition"),
        ("أشعة", "Radiology"),
        ("طب الأسرة", "Family Medicine")
    };

    private readonly NabdaDbContext _context;

    public DefaultSpecialtiesCreator(NabdaDbContext context)
    {
        _context = context;
    }

    public void Create()
    {
        if (_context.Set<Specialty>().IgnoreQueryFilters().Any())
        {
            return;
        }

        _context.Set<Specialty>().AddRange(Specialties.Select((s, index) => new Specialty
        {
            NameAr = s.Ar,
            NameEn = s.En,
            NormalizedName = ArabicText.Normalize(s.Ar),
            SortOrder = index + 1
        }));
        _context.SaveChanges();
    }
}
