using System.Diagnostics;

namespace HanScan
{
    internal class Program
    {
        static void Main(string[] args)
        {
            string tesseractPath = @"C:\Program Files\Tesseract-OCR\tesseract.exe";

            string imagePath = @"C:\Users\santi\OneDrive\Imágenes\korean2.jpg";

            var startInfo = new ProcessStartInfo
            {
                FileName = tesseractPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add(imagePath);
            startInfo.ArgumentList.Add("stdout");
            startInfo.ArgumentList.Add("-l");
            startInfo.ArgumentList.Add("kor");

            using Process process = new Process
            {
                StartInfo = startInfo
            };

            process.Start();

            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();

            process.WaitForExit();

            Console.WriteLine("Texto reconocido:");
            Console.WriteLine(output);

            Console.WriteLine("Errores:");
            Console.WriteLine(error);

            Console.WriteLine($"Código de salida: {process.ExitCode}");
        }
    }
}
