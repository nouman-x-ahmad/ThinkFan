using System;
using System.Windows.Forms;

namespace ThinkFan
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool sim = false, hw = false, noElevate = false;
            int page = 0;
            string shot = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--sim") sim = true;
                else if (args[i] == "--shot" && i + 1 < args.Length) shot = args[++i];
                else if (args[i] == "--page" && i + 1 < args.Length) int.TryParse(args[++i], out page);
                else if (args[i] == "--hw") hw = true;               // with --shot: use the real backend instead of simulation
                else if (args[i] == "--no-elevate") noElevate = true; // never auto-restart as administrator
            }
            if (shot != null && !hw) sim = true;
            if (shot != null) noElevate = true;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Theme.InitScale();
            MainForm form = new MainForm(sim, noElevate);

            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(e.Exception.Message, "ThinkFan error");
            };

            if (shot != null)
            {
                form.Show();
                Application.DoEvents();
                form.CaptureScreenshot(shot, page);
                return;
            }
            Application.Run(form);
        }
    }
}
