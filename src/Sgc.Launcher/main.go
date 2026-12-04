// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// The elevated launcher (issue #183, docs/elevated-helper.md "The launcher"). An app starts
// this program with Windows' administrator prompt, under the helper's name
// (X.Elevated.exe). It starts the app's managed helper, X.Elevated.Helper.exe beside it,
// with the same arguments and a small environment of its own, waits, and ends with the
// helper's exit code. It exists because Windows gives an elevated program the person's own
// environment variables (HKCU\Environment), and .NET loads code and writes files they name
// before any of the helper's own code runs.
//
// Nothing here reads the environment, the current folder, the PATH or any file but the
// helper it starts. The only packages are syscall and unsafe. Go's runtime itself reads
// GODEBUG, GOGC, GOMEMLIMIT, GOMAXPROCS and GOTRACEBACK: none of them names a file or a
// library, so they can only slow or stop this program. Go loads Windows' libraries from
// System32 alone.
package main

import (
	"syscall"
	"unsafe"
)

// cannotStart is what this program ends with when it could not start the helper or could not
// wait for it. A helper ends with 0, 1 or 2 (ElevatedHost: 2 is its own refusal), so the two
// can be told apart. One case cannot: Go's runtime ends a program it gives up on, such as one
// started with a GOMEMLIMIT it cannot read, with 2 of its own.
const cannotStart = 3

const (
	helperSuffix = ".Helper.exe"
	longestPath  = 32768

	loadLibrarySearchSystem32 = 0x800

	createUnicodeEnvironment   = 0x400
	extendedStartupInfoPresent = 0x80000

	attributeMitigationPolicy = 0x20007
	attributeJobList          = 0x2000d
	// no extension points (AppInit and the like), no code from a network share, none from a
	// file a low-integrity program could write, and System32 first for a library's name
	mitigations = uint64(1)<<32 | uint64(1)<<52 | uint64(1)<<56 | uint64(1)<<60

	jobExtendedLimitInformation = 9
	jobKillOnClose              = 0x2000
	jobSilentBreakaway          = 0x1000
)

var (
	kernel32                          = syscall.NewLazyDLL("kernel32.dll") // already loaded: this program is linked to it
	setDefaultDllDirectories          = kernel32.NewProc("SetDefaultDllDirectories")
	getModuleFileName                 = kernel32.NewProc("GetModuleFileNameW")
	getSystemDirectory                = kernel32.NewProc("GetSystemDirectoryW")
	getSystemWindowsDirectory         = kernel32.NewProc("GetSystemWindowsDirectoryW")
	getCommandLine                    = kernel32.NewProc("GetCommandLineW")
	createProcess                     = kernel32.NewProc("CreateProcessW")
	createJobObject                   = kernel32.NewProc("CreateJobObjectW")
	setInformationJobObject           = kernel32.NewProc("SetInformationJobObject")
	initializeProcThreadAttributeList = kernel32.NewProc("InitializeProcThreadAttributeList")
	updateProcThreadAttribute         = kernel32.NewProc("UpdateProcThreadAttribute")
)

// What the attribute list of start points at. UpdateProcThreadAttribute keeps the address
// alone, where Go's collector does not see it, so these must be variables of the package:
// one of start's own could be freed, and used for something else, before CreateProcessW
// reads it (the person's GOGC and GOMEMLIMIT decide when the collector runs).
var (
	mitigationPolicy = mitigations
	helperJob        uintptr
)

type startupInfoEx struct {
	syscall.StartupInfo
	attributes *byte
}

// jobLimits is JOBOBJECT_EXTENDED_LIMIT_INFORMATION for a 64-bit Windows.
type jobLimits struct {
	processTime, jobTime     int64
	flags                    uint32
	_                        uint32
	minWorking, maxWorking   uintptr
	activeProcesses          uint32
	_                        uint32
	affinity                 uintptr
	priority, scheduling     uint32
	io                       [6]uint64
	processMemory, jobMemory uintptr
	peakProcess, peakJob     uintptr
}

func main() {
	syscall.ExitProcess(run())
}

func run() (code uint32) {
	defer func() {
		if recover() != nil {
			code = cannotStart // a function this Windows does not have: LazyProc says so by panicking
		}
	}()
	if r, _, _ := setDefaultDllDirectories.Call(loadLibrarySearchSystem32); r == 0 {
		return cannotStart
	}
	helper, folder, ok := helperBeside(pathFrom(getModuleFileName, true))
	windows, system := pathFrom(getSystemWindowsDirectory, false), pathFrom(getSystemDirectory, false)
	if !ok || !fullPath(windows) || !fullPath(system) {
		return cannotStart
	}
	line, _, _ := getCommandLine.Call()
	if line == 0 {
		return cannotStart
	}
	command := append(wide(`"`+helper+`"`), arguments(commandLine(line))...)
	return start(helper, command, folder, environment(windows, system))
}

// pathFrom asks Windows for a path: the module's own (GetModuleFileNameW takes the module
// first, the folder calls only a buffer). Empty when Windows does not say or it is too long.
func pathFrom(call *syscall.LazyProc, module bool) string {
	buf := make([]uint16, longestPath)
	var n uintptr
	if module {
		n, _, _ = call.Call(0, uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)))
	} else {
		n, _, _ = call.Call(uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)))
	}
	if n == 0 || n >= uintptr(len(buf)) {
		return ""
	}
	return syscall.UTF16ToString(buf[:n])
}

// fullPath is true for a path on a drive (C:\...): not a share, a device or a relative path.
func fullPath(p string) bool {
	return len(p) > 3 && (p[0]|0x20) >= 'a' && (p[0]|0x20) <= 'z' && p[1] == ':' && p[2] == '\\'
}

// helperBeside names the managed helper of the launcher at self: X.exe starts X.Helper.exe in its own folder.
func helperBeside(self string) (helper, folder string, ok bool) {
	if !fullPath(self) || len(self) < 5 || !isExe(self[len(self)-4:]) {
		return "", "", false
	}
	end := len(self) - 1
	for self[end] != '\\' {
		end--
	}
	if end == 2 {
		return "", "", false // the top of a drive is never an install folder
	}
	return self[:len(self)-4] + helperSuffix, self[:end], true
}

func isExe(s string) bool {
	return s[0] == '.' && s[1]|0x20 == 'e' && s[2]|0x20 == 'x' && s[3]|0x20 == 'e'
}

// environment is all the helper gets: what Windows itself says about where it is, a PATH
// and temporary folder only administrators can change, and .NET's diagnostics (profiler,
// debugger, the pipe other programs can ask it things over) off. In the order Windows
// wants, by name.
func environment(windows, system string) []string {
	temp := windows + `\SystemTemp`
	return []string{
		`ComSpec=` + system + `\cmd.exe`,
		`DOTNET_EnableDiagnostics=0`,
		`PATH=` + system + `;` + windows,
		`PATHEXT=.COM;.EXE`,
		`SystemDrive=` + windows[:2],
		`SystemRoot=` + windows,
		`TEMP=` + temp,
		`TMP=` + temp,
		`windir=` + windows,
	}
}

// block is an environment as CreateProcessW takes it.
func block(vars []string) []uint16 {
	var b []uint16
	for _, v := range vars {
		b = append(append(b, wide(v)...), 0)
	}
	return append(b, 0)
}

func wide(s string) []uint16 {
	w, err := syscall.UTF16FromString(s)
	if err != nil {
		syscall.ExitProcess(cannotStart) // a NUL in a path: Windows never says one
	}
	return w[:len(w)-1]
}

func commandLine(p uintptr) []uint16 {
	first := *(**uint16)(unsafe.Pointer(&p))
	n := 0
	for *(*uint16)(unsafe.Add(unsafe.Pointer(first), n*2)) != 0 {
		n++
	}
	return unsafe.Slice(first, n)
}

// arguments is a command line without the program at its front, exactly as it was written:
// the program ends as Windows' own rule says, at its closing quote or the first white space.
func arguments(line []uint16) []uint16 {
	quoted := false
	for i, c := range line {
		if c == '"' {
			quoted = !quoted
		} else if !quoted && (c == ' ' || c == '\t') {
			return line[i:]
		}
	}
	return nil
}

// start runs the helper and waits for it. The two live and die together: Windows makes the
// helper inside a job (one call, so there is no moment at which it exists outside it) and
// ends the job when its last handle, this program's, is closed. What the helper itself
// starts (sc.exe, netsh.exe) is not in the job.
func start(helper string, command []uint16, folder string, vars []string) uint32 {
	helperJob, _, _ = createJobObject.Call(0, 0)
	if helperJob == 0 {
		return cannotStart
	}
	limits := jobLimits{flags: jobKillOnClose | jobSilentBreakaway}
	if r, _, _ := setInformationJobObject.Call(helperJob, jobExtendedLimitInformation, uintptr(unsafe.Pointer(&limits)), unsafe.Sizeof(limits)); r == 0 {
		return cannotStart
	}

	const count = 2
	var size uintptr
	initializeProcThreadAttributeList.Call(0, count, 0, uintptr(unsafe.Pointer(&size))) // says how big; it always "fails"
	if size == 0 || size > 4096 {
		return cannotStart
	}
	attributes := make([]byte, size)
	if r, _, _ := initializeProcThreadAttributeList.Call(uintptr(unsafe.Pointer(&attributes[0])), count, 0, uintptr(unsafe.Pointer(&size))); r == 0 {
		return cannotStart
	}
	if r, _, _ := updateProcThreadAttribute.Call(uintptr(unsafe.Pointer(&attributes[0])), 0, attributeMitigationPolicy, uintptr(unsafe.Pointer(&mitigationPolicy)), unsafe.Sizeof(mitigationPolicy), 0, 0); r == 0 {
		return cannotStart
	}
	if r, _, _ := updateProcThreadAttribute.Call(uintptr(unsafe.Pointer(&attributes[0])), 0, attributeJobList, uintptr(unsafe.Pointer(&helperJob)), unsafe.Sizeof(helperJob), 0, 0); r == 0 {
		return cannotStart
	}

	exe, dir, env := append(wide(helper), 0), append(wide(folder), 0), block(vars)
	command = append(command, 0)
	var info startupInfoEx
	info.Cb = uint32(unsafe.Sizeof(info))
	info.attributes = &attributes[0]
	var child syscall.ProcessInformation
	// no handle of this program's is inherited, and the helper is named in full, so nothing is searched for
	r, _, _ := createProcess.Call(uintptr(unsafe.Pointer(&exe[0])), uintptr(unsafe.Pointer(&command[0])), 0, 0, 0,
		createUnicodeEnvironment|extendedStartupInfoPresent,
		uintptr(unsafe.Pointer(&env[0])), uintptr(unsafe.Pointer(&dir[0])), uintptr(unsafe.Pointer(&info)), uintptr(unsafe.Pointer(&child)))
	if r == 0 {
		return cannotStart // also when Windows will not put it in the job: it is then not started
	}
	if event, err := syscall.WaitForSingleObject(child.Process, syscall.INFINITE); err != nil || event != syscall.WAIT_OBJECT_0 {
		return cannotStart // the job ends the helper with this program
	}
	var code uint32
	if syscall.GetExitCodeProcess(child.Process, &code) != nil {
		return cannotStart
	}
	return code
}
