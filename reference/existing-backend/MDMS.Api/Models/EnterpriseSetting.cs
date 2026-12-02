using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class EnterpriseSetting
{
    public int SettingId { get; set; }

    public int? DataRetentionPeriod { get; set; }

    public int? AutoLogoutTimer { get; set; }

    public int? AuditLogRetention { get; set; }

    public string? TimeZone { get; set; }

    public string? DefaultLanguage { get; set; }

    public string? Currency { get; set; }

    public bool? EmailNotifications { get; set; }

    public bool? Smsnotifications { get; set; }
}
