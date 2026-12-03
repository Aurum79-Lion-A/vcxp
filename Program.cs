namespace VCXP;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();

        // Make Windows open .vcxp files with this application (first run / when the exe moves)
        FileAssociation.EnsureRegistered();

        // When a .vcxp file is double-clicked, Windows passes its path as the first argument
        string? startupFile = args.Length > 0 ? args[0] : null;
        Application.Run(new Form1(startupFile));
    }
}
