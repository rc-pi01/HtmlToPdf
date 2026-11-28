using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HtmlToPdf
{
	/// <summary>
	/// Job Object di Windows con JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE.
	/// I processi assegnati al job (e i loro figli) vengono terminati da Windows quando
	/// l'handle del job viene chiuso: esplicitamente con Dispose oppure automaticamente
	/// quando il processo host termina, anche se viene ucciso (crash, recycle di IIS, Task Manager).
	/// Evita così che Chrome resti in esecuzione orfano.
	/// </summary>
	internal sealed class ProcessJob: IDisposable
	{
		private readonly JobHandle Handle;

		private ProcessJob(JobHandle JobObjectHandle)
		{
			Handle = JobObjectHandle;
		}

		/// <summary>
		/// Crea un job e vi assegna il processo indicato.
		/// </summary>
		/// <returns>Il job, oppure null se non è stato possibile crearlo o assegnarvi il processo
		/// (in tal caso la chiusura di Chrome resta affidata a Stop()).</returns>
		public static ProcessJob TryCreateFor(Process TargetProcess)
		{
			JobHandle NewHandle = null;
			try
			{
				NewHandle = CreateJobObject(IntPtr.Zero, null);
				if(NewHandle.IsInvalid)
				{
					NewHandle.Dispose();
					return(null);
				}

				JOBOBJECT_EXTENDED_LIMIT_INFORMATION Info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
				Info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
				int Length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
				IntPtr InfoPtr = Marshal.AllocHGlobal(Length);
				try
				{
					Marshal.StructureToPtr(Info, InfoPtr, false);
					if(!SetInformationJobObject(NewHandle, JobObjectExtendedLimitInformation, InfoPtr, (uint)Length))
					{
						NewHandle.Dispose();
						return(null);
					}
				}
				finally
				{
					Marshal.FreeHGlobal(InfoPtr);
				}

				if(!AssignProcessToJobObject(NewHandle, TargetProcess.Handle))
				{
					NewHandle.Dispose();
					return(null);
				}

				return(new ProcessJob(NewHandle));
			}
			catch
			{
				if(NewHandle != null)
				{
					NewHandle.Dispose();
				}
				return(null);
			}
		}

		/// <summary>
		/// Indica se il processo appartiene a questo job.
		/// </summary>
		public bool Contains(Process TargetProcess)
		{
			bool Result;
			return(IsProcessInJob(TargetProcess.Handle, Handle, out Result) && Result);
		}

		/// <summary>
		/// Chiude l'handle del job: Windows termina tutti i processi del job.
		/// </summary>
		public void Dispose()
		{
			Handle.Dispose();
		}

		#region Win32

		private const int JobObjectExtendedLimitInformation = 9;
		private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

		private sealed class JobHandle: SafeHandleZeroOrMinusOneIsInvalid
		{
			public JobHandle()
				: base(true)
			{
			}

			protected override bool ReleaseHandle()
			{
				return(CloseHandle(handle));
			}
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
		{
			public long PerProcessUserTimeLimit;
			public long PerJobUserTimeLimit;
			public uint LimitFlags;
			public UIntPtr MinimumWorkingSetSize;
			public UIntPtr MaximumWorkingSetSize;
			public uint ActiveProcessLimit;
			public UIntPtr Affinity;
			public uint PriorityClass;
			public uint SchedulingClass;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct IO_COUNTERS
		{
			public ulong ReadOperationCount;
			public ulong WriteOperationCount;
			public ulong OtherOperationCount;
			public ulong ReadTransferCount;
			public ulong WriteTransferCount;
			public ulong OtherTransferCount;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
		{
			public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
			public IO_COUNTERS IoInfo;
			public UIntPtr ProcessMemoryLimit;
			public UIntPtr JobMemoryLimit;
			public UIntPtr PeakProcessMemoryUsed;
			public UIntPtr PeakJobMemoryUsed;
		}

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern JobHandle CreateJobObject(IntPtr JobAttributes, string Name);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool SetInformationJobObject(JobHandle Job, int InfoClass, IntPtr Info, uint InfoLength);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool AssignProcessToJobObject(JobHandle Job, IntPtr Process);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool IsProcessInJob(IntPtr Process, JobHandle Job, out bool Result);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool CloseHandle(IntPtr Handle);

		#endregion
	}
}
