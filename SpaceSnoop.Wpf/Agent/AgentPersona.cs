namespace SpaceSnoop.Wpf.Agent;

public static class AgentPersona
{
    public static string Name => LocalizationSource.Instance.Get("Agent.Persona.Name");

    public static string NameGenitive => LocalizationSource.Instance.Get("Agent.Persona.NameGenitive");

    public static string AskHeader => LocalizationSource.Instance.Get("Agent.Persona.AskHeader");

    public static string Greeting => LocalizationSource.Instance.Get("Agent.Persona.Greeting");

    public static string InputPlaceholder => LocalizationSource.Instance.Get("Agent.Persona.InputPlaceholder");

    public static string Thinking => LocalizationSource.Instance.Get("Agent.Persona.Thinking");

    public static string ReadOnlyNote => LocalizationSource.Instance.Get("Agent.Persona.ReadOnlyNote");

    public static string MutationsNote => LocalizationSource.Instance.Get("Agent.Persona.MutationsNote");

    public static string WorkingOn(string tool)
    {
        return LocalizationSource.Instance.Format("Agent.Persona.WorkingOn", tool);
    }
}
