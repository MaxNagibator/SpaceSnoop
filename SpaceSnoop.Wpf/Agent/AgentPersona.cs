namespace SpaceSnoop.Wpf.Agent;

public static class AgentPersona
{
    public static string Name => Strings.Agent_Persona_Name;

    public static string NameGenitive => Strings.Agent_Persona_NameGenitive;

    public static string AskHeader => Strings.Agent_Persona_AskHeader;

    public static string Greeting => Strings.Agent_Persona_Greeting;

    public static string InputPlaceholder => Strings.Agent_Persona_InputPlaceholder;

    public static string Thinking => Strings.Agent_Persona_Thinking;

    public static string ReadOnlyNote => Strings.Agent_Persona_ReadOnlyNote;

    public static string MutationsNote => Strings.Agent_Persona_MutationsNote;

    public static string WorkingOn(string tool)
    {
        return Strings.Format_Agent_Persona_WorkingOn(tool);
    }
}
