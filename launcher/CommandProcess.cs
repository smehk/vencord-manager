using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal sealed class CommandResult
{
    public int Code;
    public string Output;
    public string Error;
    public bool Incomplete;
}

internal sealed class CommandProcess
{
    private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1);
    private readonly Stream input;
    private bool closed;

    public CommandProcess(Stream input) { this.input = input; }

    public async Task<bool> Send(string text, bool eof, CancellationToken token)
    {
        await sendLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (closed) return false;
            if (eof)
            {
                closed = true;
                input.Dispose();
                return true;
            }
            byte[] data = Encoding.UTF8.GetBytes(text + Environment.NewLine);
            await input.WriteAsync(data, 0, data.Length, token).ConfigureAwait(false);
            await input.FlushAsync(token).ConfigureAwait(false);
            return true;
        }
        catch (IOException) { return false; }
        catch (ObjectDisposedException) { return false; }
        finally { sendLock.Release(); }
    }

    public static CommandResult Run(ProcessStartInfo info, CancellationToken token,
        Action<CommandProcess> ready, Action<int, string> output)
    {
        token.ThrowIfCancellationRequested();
        using (var process = new Process { StartInfo = info })
        using (var tree = new ProcessTree())
        {
            process.Start();
            tree.Attach(process);
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            using (token.Register(() => tree.Stop(process)))
            {
                ready(new CommandProcess(process.StandardInput.BaseStream));
                var readOut = Read(process.StandardOutput.BaseStream, info.StandardOutputEncoding, stdout, s => output(0, s));
                var readErr = Read(process.StandardError.BaseStream, info.StandardErrorEncoding, stderr, s => output(1, s));
                try
                {
                    while (!process.WaitForExit(80)) token.ThrowIfCancellationRequested();
                    token.ThrowIfCancellationRequested();
                    bool complete = Task.WaitAll(new Task[] { readOut, readErr }, 1500);
                    if (!complete)
                    {
                        tree.Stop(process);
                        process.StandardOutput.Dispose();
                        process.StandardError.Dispose();
                    }
                    string capturedOut, capturedErr;
                    lock (stdout) capturedOut = stdout.ToString();
                    lock (stderr) capturedErr = stderr.ToString();
                    return new CommandResult { Code = process.ExitCode, Incomplete = !complete || !readOut.Result || !readErr.Result,
                        Output = capturedOut, Error = TerminalText.Plain(capturedErr) };
                }
                finally { ready(null); }
            }
        }
    }

    private static async Task<bool> Read(Stream stream, Encoding encoding, StringBuilder capture, Action<string> output)
    {
        var terminal = new TerminalText();
        var decoder = encoding.GetDecoder();
        var bytes = new byte[4096];
        var chars = new char[encoding.GetMaxCharCount(bytes.Length)];
        bool atStart = true;
        try
        {
            int count;
            do
            {
                count = await stream.ReadAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                // Flush the decoder at EOF so a legacy accent ending the stream is not lost.
                int charsRead = decoder.GetChars(bytes, 0, count, chars, 0, count == 0);
                if (charsRead == 0) continue;
                bool hasBom = atStart && chars[0] == '\ufeff';
                atStart = false;
                string text = terminal.Filter(chars, charsRead, hasBom ? 1 : 0);
                if (text.Length == 0) continue;
                lock (capture)
                {
                    capture.Append(text);
                    if (capture.Length > 200000) capture.Remove(0, capture.Length - 160000);
                }
                output(text);
            } while (count != 0);
        }
        catch (ObjectDisposedException) { return false; }
        catch (IOException) { return false; }
        return true;
    }
}

internal sealed class TerminalText
{
    private int escape;
    private int color;
    private int digits;
    private int extended;
    private bool invalidSequence;
    private char pendingRole;
    private const char Marker = '\x1e';

    public string Filter(char[] buffer, int count, int start)
    {
        var output = new StringBuilder(count);
        for (int i = start; i < count; i++)
        {
            char c = buffer[i];
            if (escape == 1) { escape = c == '[' ? 2 : c == ']' ? 3 : 0; color = digits = extended = 0; invalidSequence = false; pendingRole = '\0'; }
            else if (escape == 2)
            {
                if (c >= '@' && c <= '~')
                {
                    if (c == 'm' && !invalidSequence)
                    {
                        ReadColor();
                        if (pendingRole != '\0') output.Append(Marker).Append(pendingRole);
                    }
                    escape = 0;
                }
                else if (c >= '0' && c <= '9')
                {
                    if (++digits <= 3) color = color * 10 + c - '0';
                    else invalidSequence = true;
                }
                else if (c == ';') { ReadColor(); color = digits = 0; }
                else invalidSequence = true;
            }
            else if (escape == 3) { if (c == '\x07') escape = 0; else if (c == '\x1b') escape = 4; }
            else if (escape == 4) escape = c == '\\' ? 0 : 3;
            else if (c == '\x1b') escape = 1;
            else if (c >= ' ' || c == '\t' || c == '\r' || c == '\n') output.Append(c);
        }
        return output.ToString();
    }

    private void ReadColor()
    {
        if (extended == -1) extended = color == 2 ? 3 : color == 5 ? 1 : 0;
        else if (extended > 0) extended--;
        else
        {
            switch (color)
            {
                case 0: case 39: pendingRole = 'T'; break;
                case 31: case 91: pendingRole = 'E'; break;
                case 32: case 92: pendingRole = 'G'; break;
                case 33: case 93: pendingRole = 'W'; break;
                case 90: pendingRole = 'M'; break;
                case 38: case 48: extended = -1; break;
            }
        }
    }

    public static string Plain(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
            if (text[i] == Marker && i + 1 < text.Length) i++;
            else result.Append(text[i]);
        return result.ToString();
    }
}

internal sealed class LegacyBytes : DecoderFallback
{
    private readonly Encoding fallback;
    public LegacyBytes(int page) { fallback = Encoding.GetEncoding(page); }
    public override int MaxCharCount { get { return 4; } }
    public override DecoderFallbackBuffer CreateFallbackBuffer() { return new LegacyBuffer(fallback); }

    private sealed class LegacyBuffer : DecoderFallbackBuffer
    {
        private readonly Encoding encoding;
        private string current = "";
        private int next;
        public LegacyBuffer(Encoding encoding) { this.encoding = encoding; }
        public override bool Fallback(byte[] bytes, int index) { current = encoding.GetString(bytes); next = 0; return current.Length != 0; }
        public override char GetNextChar() { return Remaining > 0 ? current[next++] : '\0'; }
        public override bool MovePrevious() { if (next == 0) return false; next--; return true; }
        public override int Remaining { get { return current.Length - next; } }
    }
}

internal sealed class ProcessTree : IDisposable
{
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, IntPtr info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateJobObject(SafeFileHandle job, uint code);
    private readonly SafeFileHandle job;
    private bool attached;
    private int stopping;

    public ProcessTree()
    {
        job = CreateJobObject(IntPtr.Zero, null);
        if (job.IsInvalid) return;
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, with JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE.
        int size = IntPtr.Size == 8 ? 144 : 112;
        var info = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, info, size);
            Marshal.WriteInt32(info, 16, 0x2000);
            if (!SetInformationJobObject(job, 9, info, (uint)size)) job.Dispose();
        }
        finally { Marshal.FreeHGlobal(info); }
    }

    public void Attach(Process process)
    {
        try { attached = !job.IsInvalid && !job.IsClosed && AssignProcessToJobObject(job, process.Handle); }
        catch (InvalidOperationException) { }
    }

    public void Stop(Process process)
    {
        if (Interlocked.Exchange(ref stopping, 1) != 0) return;
        if (attached && TerminateJobObject(job, 1)) return;
        try
        {
            if (process.HasExited) return;
            using (var killer = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/T /F /PID " + process.Id)
                { UseShellExecute = false, CreateNoWindow = true }))
                killer.WaitForExit(2000);
            if (!process.HasExited) process.Kill();
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public void Dispose() { job.Dispose(); }
}
