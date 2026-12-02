using System.Collections.Generic;

namespace Flowmodoro.Models;

public class AppData
{
    public long VaultBalanceMs { get; set; } = 0;
    public Dictionary<string, DailyStats> DailyStats { get; set; } = new();
    public List<SessionRecord> Sessions { get; set; } = new();
    public List<TodoItem> Todos { get; set; } = new();
    public List<RecurringTodoTemplate> RecurringTodos { get; set; } = new();
    public List<ScheduledTestItem> ScheduledTests { get; set; } = new();
    public bool IsReactorMeltdownActive { get; set; } = false;
    public System.DateTime? MeltdownGraceExpiryUtc { get; set; } = null;
    public string? ActiveScheduledTestId { get; set; } = null;
    public string LastTodoRolloverDate { get; set; } = string.Empty;
    public string LastFirstBloodUnlockDate { get; set; } = string.Empty;
}
