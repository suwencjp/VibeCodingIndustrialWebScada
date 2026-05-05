using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.Application;

public class AlarmEngine
{
    private readonly ILogger<AlarmEngine> _logger;
    private readonly Dictionary<string, AlarmRuleState> _ruleStates = new();

    public event EventHandler<AlarmEventArgs>? AlarmRaised;
    public event EventHandler<AlarmEventArgs>? AlarmCleared;

    public AlarmEngine(ILogger<AlarmEngine> logger)
    {
        _logger = logger;
    }

    public void Initialize(IEnumerable<Device> devices)
    {
        _ruleStates.Clear();
        foreach (var device in devices)
        {
            foreach (var tag in device.Tags)
            {
                foreach (var rule in tag.AlarmRules)
                {
                    _ruleStates[rule.RuleId] = new AlarmRuleState(rule);
                }
            }
        }
    }

    public List<AlarmRecord> Evaluate(IReadOnlyDictionary<string, TagValue> snapshot)
    {
        var records = new List<AlarmRecord>();
        var now = DateTime.UtcNow;

        foreach (var (ruleId, state) in _ruleStates)
        {
            if (!snapshot.TryGetValue(state.Rule.TagId, out var tagValue))
                continue;

            if (tagValue.Quality != QualityCode.Good || tagValue.Value is null)
                continue;

            if (!TryGetDouble(tagValue.Value, out var numericValue))
                continue;

            var isActive = EvaluateCondition(state.Rule, numericValue);
            var deadband = state.Rule.Threshold * state.Rule.DeadbandPercent / 100.0;

            switch (state.State)
            {
                case AlarmState.Normal when isActive:
                    state.PendingSince = now;
                    state.State = AlarmState.Pending;
                    break;

                case AlarmState.Pending when isActive:
                    if (state.Rule.DelaySeconds > 0 &&
                        state.PendingSince.HasValue &&
                        (now - state.PendingSince.Value).TotalSeconds < state.Rule.DelaySeconds)
                        break;
                    state.State = AlarmState.Active;
                    var alarmRecord = CreateRecord(state.Rule, tagValue, now, isCleared: false);
                    records.Add(alarmRecord);
                    _logger.LogWarning("报警触发: {RuleId} - {Message}, 值={Value}",
                        ruleId, state.Rule.Message, numericValue);
                    break;

                case AlarmState.Pending when !isActive:
                    state.State = AlarmState.Normal;
                    state.PendingSince = null;
                    break;

                case AlarmState.Active when !isActive:
                    var isCleared = CheckDeadband(state.Rule, numericValue, deadband);
                    if (isCleared)
                    {
                        state.State = AlarmState.Normal;
                        state.ActiveRecord = null;
                        var clearRecord = CreateRecord(state.Rule, tagValue, now, isCleared: true);
                        records.Add(clearRecord);
                        _logger.LogInformation("报警解除: {RuleId}", ruleId);
                    }
                    break;
            }
        }
        return records;
    }

    private static bool EvaluateCondition(AlarmRule rule, double value) => rule.Type switch
    {
        AlarmType.High => value > rule.Threshold,
        AlarmType.HighHigh => value > rule.Threshold,
        AlarmType.Low => value < rule.Threshold,
        AlarmType.LowLow => value < rule.Threshold,
        _ => false
    };

    private static bool CheckDeadband(AlarmRule rule, double value, double deadband) => rule.Type switch
    {
        AlarmType.High or AlarmType.HighHigh => value < (rule.Threshold - deadband),
        AlarmType.Low or AlarmType.LowLow => value > (rule.Threshold + deadband),
        _ => true
    };

    private static AlarmRecord CreateRecord(AlarmRule rule, TagValue tagValue, DateTime now, bool isCleared) => new()
    {
        TagId = rule.TagId,
        RuleId = rule.RuleId,
        Type = rule.Type,
        Severity = rule.Severity,
        Message = rule.Message,
        TriggerValue = Convert.ToDouble(tagValue.Value),
        Threshold = rule.Threshold,
        Timestamp = now,
        IsCleared = isCleared,
        ClearTime = isCleared ? now : null
    };

    private static bool TryGetDouble(object value, out double result)
    {
        try
        {
            result = Convert.ToDouble(value);
            return true;
        }
        catch
        {
            result = 0;
            return false;
        }
    }

    private enum AlarmState { Normal, Pending, Active }

    private class AlarmRuleState
    {
        public AlarmRule Rule { get; }
        public AlarmState State { get; set; } = AlarmState.Normal;
        public DateTime? PendingSince { get; set; }
        public AlarmRecord? ActiveRecord { get; set; }

        public AlarmRuleState(AlarmRule rule) => Rule = rule;
    }
}

public class AlarmEventArgs : EventArgs
{
    public AlarmRecord Record { get; }
    public AlarmEventArgs(AlarmRecord record) => Record = record;
}