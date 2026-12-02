using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class AuditLog
{
    public long LogId { get; set; }

    public int? UserId { get; set; }

    public string Action { get; set; } = null!;

    public string? Resource { get; set; }

    public string? Status { get; set; }

    public DateTime? Timestamp { get; set; }

    public virtual User? User { get; set; }
}
