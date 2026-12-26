using Microsoft.EntityFrameworkCore;
using Nabda.Geography;
using Nabda.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nabda.EntityFrameworkCore.Seed.Geography;

/// <summary>
/// Adds the units of a data file that are not in the database yet, matched by their code. Existing units, renamed,
/// deactivated or deleted by an admin, are never changed.
/// </summary>
public class GeographyImporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly NabdaDbContext _context;

    public GeographyImporter(NabdaDbContext context)
    {
        _context = context;
    }

    /// <summary>Loads every file in the Data folder. A new governorate is a new file there.</summary>
    public void ImportAll()
    {
        var assembly = typeof(GeographyImporter).Assembly;
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.Contains(".Seed.Geography.Data.") && n.EndsWith(".json"))
                     .OrderBy(n => n, StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name);
            Import(stream);
        }
    }

    /// <summary>A parent comes before its children in the file, or is already in the database.</summary>
    public void Import(Stream json)
    {
        var file = JsonSerializer.Deserialize<GeographyFile>(json, JsonOptions);

        // Loading everything also links each tracked unit to its parent.
        var units = _context.Set<GeoUnit>().IgnoreQueryFilters().ToList();
        var byCode = units.Where(u => u.Code != null).ToDictionary(u => u.Code);

        // Codes seen so far in this file, including those not loaded because an admin removed their parent.
        var earlier = new HashSet<string>();

        foreach (var entry in file.Units)
        {
            if (entry.ParentCode != null && !byCode.ContainsKey(entry.ParentCode) && !earlier.Contains(entry.ParentCode))
            {
                throw new InvalidDataException($"Unit {entry.Code} has an unknown parent {entry.ParentCode}.");
            }

            earlier.Add(entry.Code);

            if (byCode.ContainsKey(entry.Code))
            {
                continue;
            }

            GeoUnit parent = null;
            if (entry.ParentCode != null && (!byCode.TryGetValue(entry.ParentCode, out parent) || parent.IsDeleted))
            {
                continue;
            }

            if (!GeoUnit.IsValidParent(entry.Level, parent?.Level))
            {
                throw new InvalidDataException($"Unit {entry.Code} has a parent of the wrong level.");
            }

            var normalized = ArabicText.Normalize(entry.NameAr);
            var sameName = units.FirstOrDefault(u => !u.IsDeleted && u.Parent == parent &&
                (u.NormalizedName == normalized ||
                 string.Equals(u.NameEn, entry.NameEn, StringComparison.OrdinalIgnoreCase)));
            if (sameName != null)
            {
                // An admin added it by hand: take it over, unless it is something else.
                if (sameName.Code == null && sameName.Level == entry.Level)
                {
                    sameName.Code = entry.Code;
                    byCode.Add(entry.Code, sameName);
                }

                continue;
            }

            var unit = new GeoUnit
            {
                Parent = parent,
                Level = entry.Level,
                Code = entry.Code,
                NameAr = entry.NameAr,
                NameEn = entry.NameEn,
                NormalizedName = normalized
            };
            _context.Set<GeoUnit>().Add(unit);
            units.Add(unit);
            byCode.Add(entry.Code, unit);
        }

        _context.SaveChanges();
    }

    private class GeographyFile
    {
        public List<GeographyEntry> Units { get; set; }
    }

    private class GeographyEntry
    {
        public string Code { get; set; }

        public string ParentCode { get; set; }

        public GeoLevel Level { get; set; }

        public string NameAr { get; set; }

        public string NameEn { get; set; }
    }
}
