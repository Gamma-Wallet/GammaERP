using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Platform;

/// <summary>
/// A pack update applied to a company (owner): its name, the pack's country, how many rows it added, changed and switched off, how many it left
/// out (the company changed them, or lacks what they need) and the report of each. Who and when are the row's own columns. An update is applied
/// once per company.
/// </summary>
[Table("tbl_pack_update")]
public sealed class PackUpdate : Row
{
    public string Name { get; set; } = string.Empty;

    public string Country { get; set; } = string.Empty;

    public int Added { get; set; }

    public int Changed { get; set; }

    public int SwitchedOff { get; set; }

    public int LeftOut { get; set; }

    /// <summary>What happened to each row of the update, as the preview showed it.</summary>
    public JsonNode? Report { get; set; }
}
