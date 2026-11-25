using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class Alert
{
    public int AlertId { get; set; }

    public int ZoneId { get; set; }

    public int? MeterId { get; set; }

    public string Title { get; set; } = null!;

    public string? Description { get; set; }

    public string Severity { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime? CreatedAt { get; set; }

    public virtual Meter? Meter { get; set; }

    public virtual Zone Zone { get; set; } = null!;
}
