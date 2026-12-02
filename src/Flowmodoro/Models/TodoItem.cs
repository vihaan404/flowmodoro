using System;

namespace Flowmodoro.Models;

public class TodoItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = string.Empty;
    public bool IsCompleted { get; set; } = false;
    public string DateKey { get; set; } = string.Empty; // yyyy-MM-dd
    public int Order { get; set; } = 0;
    public string? RecurringTemplateId { get; set; } = null;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
