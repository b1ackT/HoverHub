namespace HoverHub.Core;

// Modules register explicitly; never load arbitrary DLLs. Recorder/replay/map
// learning/profiles/Utility AI/LLM expose values/actions via these host contracts.
public interface ICopilotExtension
{
    string Id { get; }
    void Register(BlackboardRegistry board,CopilotActionDispatcher actions);
    IEnumerable<(string Key,object? Value,string Source,BoardValidity Validity)> Observe(WarThunderSnapshot? telemetry,DateTimeOffset now);
}
