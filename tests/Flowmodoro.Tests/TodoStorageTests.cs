using System;
using System.IO;
using System.Linq;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class TodoStorageTests : IDisposable
{
    private readonly string _testDir;
    private readonly StorageService _storage;

    public TodoStorageTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "FlowmodoroTodoTests_" + Guid.NewGuid().ToString("N"));
        _storage = new StorageService(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, true); } catch { }
        }
    }

    [Fact]
    public void Todo_AddAndToggle_PreservesItemAndSetsCompletion()
    {
        var item = _storage.AddTodo("Write design doc");
        Assert.NotNull(item);
        Assert.Equal("Write design doc", item.Text);
        Assert.False(item.IsCompleted);

        bool completed = _storage.ToggleTodo(item.Id);
        Assert.True(completed);

        var list = _storage.GetTodayTodos();
        Assert.Single(list);
        Assert.True(list[0].IsCompleted);
        Assert.Equal("Write design doc", list[0].Text); // Item not deleted!
    }

    [Fact]
    public void Todo_Delete_RemovesItemFromToday()
    {
        var item1 = _storage.AddTodo("Task 1");
        var item2 = _storage.AddTodo("Task 2");

        Assert.Equal(2, _storage.GetTodayTodos().Count);

        _storage.DeleteTodo(item1.Id);

        var list = _storage.GetTodayTodos();
        Assert.Single(list);
        Assert.Equal("Task 2", list[0].Text);
    }

    [Fact]
    public void Todo_Reorder_PersistsOrderCorrectly()
    {
        var item1 = _storage.AddTodo("Task 1");
        var item2 = _storage.AddTodo("Task 2");
        var item3 = _storage.AddTodo("Task 3");

        // Swap 1 and 3: [item3, item2, item1]
        _storage.ReorderTodos(new() { item3.Id, item2.Id, item1.Id });

        var list = _storage.GetTodayTodos();
        Assert.Equal("Task 3", list[0].Text);
        Assert.Equal("Task 2", list[1].Text);
        Assert.Equal("Task 1", list[2].Text);
    }

    [Fact]
    public void Todo_Rollover_PrunesPriorTasksAndRecreatesRecurringHabits()
    {
        string yesterday = "2026-10-04";
        string today = "2026-10-05";

        // Add 1 unfinished task and 1 completed task yesterday
        var unfinished = _storage.AddTodo("Review PR", null, yesterday);
        var completed = _storage.AddTodo("Drink coffee", null, yesterday);
        _storage.ToggleTodo(completed.Id);

        // Add a recurring habit yesterday
        var template = _storage.AddRecurringTemplate("Morning Standup");
        // That habit created a todo for yesterday:
        var habitTodo = _storage.Data.Todos.First(t => t.RecurringTemplateId == template.Id);
        habitTodo.DateKey = yesterday;
        _storage.Data.LastTodoRolloverDate = yesterday;
        _storage.SaveData();

        // Perform rollover to today
        _storage.CheckAndPerformTodoRollover(today);

        var todayList = _storage.GetTodayTodos(today);

        // Expected under Zero-Rollover Protocol:
        // 1. "Review PR" did NOT roll over into today (procrastination trap eliminated)
        // 2. "Drink coffee" stayed pruned
        // 3. "Morning Standup" exists for today as a FRESH new instance
        Assert.DoesNotContain(todayList, t => t.Text == "Review PR");
        Assert.DoesNotContain(todayList, t => t.Text == "Drink coffee");
        
        // Exactly ONE Morning Standup for today
        var standupsToday = todayList.Where(t => t.Text == "Morning Standup").ToList();
        Assert.Single(standupsToday);
        Assert.False(standupsToday[0].IsCompleted);
    }

    [Fact]
    public void Todo_RecurringHabit_AddAndToggleTemplate()
    {
        var tpl = _storage.AddRecurringTemplate("Daily Workout");
        Assert.NotNull(tpl);
        Assert.True(tpl.IsActive);

        // Check it was added to today's tasks
        var todayList = _storage.GetTodayTodos();
        Assert.Contains(todayList, t => t.Text == "Daily Workout" && t.RecurringTemplateId == tpl.Id);

        // Toggle template active state -> uncompleted instance removed from today's tasks
        bool active = _storage.ToggleRecurringTemplate(tpl.Id);
        Assert.False(active);
        Assert.DoesNotContain(_storage.GetTodayTodos(), t => t.RecurringTemplateId == tpl.Id);

        // Toggle back on -> re-added to today's tasks
        bool reactivated = _storage.ToggleRecurringTemplate(tpl.Id);
        Assert.True(reactivated);
        Assert.Contains(_storage.GetTodayTodos(), t => t.RecurringTemplateId == tpl.Id);

        // Delete template -> removes template and today's uncompleted instance
        _storage.DeleteRecurringTemplate(tpl.Id);
        Assert.Empty(_storage.GetRecurringTemplates());
        Assert.DoesNotContain(_storage.GetTodayTodos(), t => t.RecurringTemplateId == tpl.Id);
    }

    [Fact]
    public void Todo_Rollover_PrunesOldCompletedAndNormalizesOrder()
    {
        string day1 = "2026-10-01";
        string day2 = "2026-10-02";

        var t1 = _storage.AddTodo("Completed old task", null, day1);
        var t2 = _storage.AddTodo("Unfinished task A", null, day1);
        var t3 = _storage.AddTodo("Unfinished task B", null, day1);
        t2.Order = 5;
        t3.Order = 10;
        _storage.ToggleTodo(t1.Id);
        _storage.Data.LastTodoRolloverDate = day1;
        _storage.SaveData();

        var day2Todos = _storage.GetTodayTodos(day2);

        // Zero-Rollover Protocol: Incomplete tasks from day1 do not roll over to day2.
        // Completed task from day1 was pruned from Data.Todos completely
        Assert.DoesNotContain(_storage.Data.Todos, t => t.Id == t1.Id);
        Assert.Empty(day2Todos);
    }

    [Fact]
    public void Todo_UpdateTodoText_TrimsAndIgnoresWhitespace()
    {
        var item = _storage.AddTodo("Original title");
        _storage.UpdateTodoText(item.Id, "  Updated title  ");
        Assert.Equal("Updated title", _storage.GetTodayTodos().First(t => t.Id == item.Id).Text);

        // Empty/whitespace update is ignored so task text isn't wiped
        _storage.UpdateTodoText(item.Id, "   ");
        Assert.Equal("Updated title", _storage.GetTodayTodos().First(t => t.Id == item.Id).Text);
    }

    [Fact]
    public void Todo_UpdateRecurringTemplateText_UpdatesTemplateAndTodayInstanceAndFiresEvent()
    {
        int changedCount = 0;
        _storage.TodosChanged += () => changedCount++;

        var tpl = _storage.AddRecurringTemplate("Read 10 pages");
        Assert.Equal(1, changedCount);

        _storage.UpdateRecurringTemplateText(tpl.Id, "  Read 20 pages  ");
        Assert.Equal(2, changedCount);

        Assert.Equal("Read 20 pages", _storage.GetRecurringTemplates().First(t => t.Id == tpl.Id).Text);
        Assert.Equal("Read 20 pages", _storage.GetTodayTodos().First(t => t.RecurringTemplateId == tpl.Id).Text);
    }

    [Fact]
    public void Todo_TomorrowBattleRoll_PreservedAcrossRollover()
    {
        string day1 = "2026-11-02";
        string day2 = "2026-11-03";

        // Add task for today (day1)
        var todayTask = _storage.AddTodo("Finish OS Synchronization", null, day1);
        
        // Add pre-planned task for tomorrow (day2)
        var tomorrowTask = _storage.AddTodo("Multi Level Paging Deep Dive", null, day2);

        // Day 1 view: only contains day 1 task
        var day1Todos = _storage.GetTodayTodos(day1);
        Assert.Single(day1Todos);
        Assert.Equal(todayTask.Id, day1Todos[0].Id);

        // When day 2 arrives and rollover occurs:
        _storage.CheckAndPerformTodoRollover(day2);

        // Zero-Rollover Protocol: day 1 incomplete task dropped, day 2 pre-planned task active!
        var day2Todos = _storage.GetTodayTodos(day2);
        Assert.Single(day2Todos);
        Assert.Equal("Multi Level Paging Deep Dive", day2Todos[0].Text);
        Assert.Equal(tomorrowTask.Id, day2Todos[0].Id);
        Assert.DoesNotContain(day2Todos, t => t.Id == todayTask.Id);
    }

    [Fact]
    public void Todo_Tomorrow_ReorderAndPin_OperatesOnTomorrowDateKey()
    {
        string tomorrowKey = "2026-11-03";

        var t1 = _storage.AddTodo("Task A", null, tomorrowKey);
        var t2 = _storage.AddTodo("Task B", null, tomorrowKey);
        var t3 = _storage.AddTodo("Task C", null, tomorrowKey);

        // Pin Task C to top in tomorrow's list
        bool pinned = _storage.PinTodoToTop(t3.Id, tomorrowKey);
        Assert.True(pinned);

        var list = _storage.GetTodayTodos(tomorrowKey);
        Assert.Equal(t3.Id, list[0].Id);
        Assert.Equal(t1.Id, list[1].Id);
        Assert.Equal(t2.Id, list[2].Id);

        // Reorder tomorrow list
        _storage.ReorderTodos(new() { t2.Id, t1.Id, t3.Id }, tomorrowKey);
        list = _storage.GetTodayTodos(tomorrowKey);
        Assert.Equal(t2.Id, list[0].Id);
        Assert.Equal(t1.Id, list[1].Id);
        Assert.Equal(t3.Id, list[2].Id);
    }
}
