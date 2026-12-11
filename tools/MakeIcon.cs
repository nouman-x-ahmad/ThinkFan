using System;
using System.IO;
using ThinkFan;

static class MakeIcon
{
    static int Main(string[] args)
    {
        if (args.Length < 1) { Console.Error.WriteLine("usage: MakeIcon out.ico"); return 1; }
        File.WriteAllBytes(args[0], AppIcon.IcoBytes(AppIcon.IconSizes));
        return 0;
    }
}
