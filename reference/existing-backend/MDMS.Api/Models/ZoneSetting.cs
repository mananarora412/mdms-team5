using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class ZoneSetting
{
    public int SettingId { get; set; }

    public int ZoneId { get; set; }

    public decimal? HighConsumptionThreshold { get; set; }

    public decimal? LowConsumptionThreshold { get; set; }

    public int? AbnormalReadingFrequency { get; set; }

    public int? InactiveMeterDuration { get; set; }

    public bool? EmailNotifications { get; set; }

    public bool? Smsnotifications { get; set; }

    public virtual Zone Zone { get; set; } = null!;
}
