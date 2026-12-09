// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Stands in for the managed helper in the launcher's tests: writes down what it was given
// to the file named by its first argument, then ends with 37.
//   - "wait": starts a program of its own first (itself, "sleep"), writes down what it was
//     given, waits for <file>.stop to appear (2 minutes at most), writes <file>.done and ends.
//     The program it started waits for <file>.child-stop (1 minute at most). The tests cannot
//     end either of the two (that is the point), so they end them this way.
//   - "pause": writes <file>.began first, waits 200 ms, then writes down what it was given, so
//     that a helper ended part-way leaves the one file without the other.
//   - "handle <n>": says which file, if any, handle n is in this process.
package main

import (
	"fmt"
	"os"
	"os/exec"
	"strconv"
	"strings"
	"syscall"
	"time"
	"unsafe"
)

var kernel32 = syscall.NewLazyDLL("kernel32.dll")

// waitFor waits until the file is there, or for at most the given time.
func waitFor(file string, most time.Duration) {
	for end := time.Now().Add(most); time.Now().Before(end); time.Sleep(20 * time.Millisecond) {
		if _, err := os.Stat(file); err == nil {
			return
		}
	}
}

func main() {
	if len(os.Args) > 2 && os.Args[1] == "sleep" {
		waitFor(os.Args[2], time.Minute)
		return
	}
	// the launcher starts a helper only on a line that begins with one of its own first words, so the
	// tests begin theirs with --pipe; the stand-in drops it, and the file to write is then first
	if len(os.Args) > 1 && os.Args[1] == "--pipe" {
		os.Args = append(os.Args[:1:1], os.Args[2:]...)
	}
	mode := ""
	if len(os.Args) > 2 {
		mode = os.Args[2]
	}
	if mode == "pause" {
		if os.WriteFile(os.Args[1]+".began", nil, 0o600) != nil {
			os.Exit(90)
		}
		time.Sleep(200 * time.Millisecond)
	}
	var policy [3]uint32 // extension points, image loads, as Windows has them for this process
	get := kernel32.NewProc("GetProcessMitigationPolicy")
	me, _ := syscall.GetCurrentProcess()
	get.Call(uintptr(me), 6, uintptr(unsafe.Pointer(&policy[0])), 4)
	get.Call(uintptr(me), 10, uintptr(unsafe.Pointer(&policy[1])), 4)
	exe, _ := os.Executable()
	cwd, _ := os.Getwd()
	child, file := 0, ""
	if mode == "wait" {
		c := exec.Command(exe, "sleep", os.Args[1]+".child-stop")
		if c.Start() == nil {
			child = c.Process.Pid
		}
	}
	if len(os.Args) > 3 && mode == "handle" {
		n, _ := strconv.ParseUint(os.Args[3], 10, 64)
		if t, _ := syscall.GetFileType(syscall.Handle(n)); t == syscall.FILE_TYPE_DISK {
			buf := make([]uint16, 1024)
			kernel32.NewProc("GetFinalPathNameByHandleW").Call(uintptr(n), uintptr(unsafe.Pointer(&buf[0])), uintptr(len(buf)), 0)
			file = syscall.UTF16ToString(buf)
		}
	}
	out := fmt.Sprintf("pid=%d\nchild=%d\nparent=%d\nexe=%s\ncwd=%s\nextension=%d\nimages=%d\nfile=%s\nargs=%q\n--\n%s\n", os.Getpid(), child, os.Getppid(), exe, cwd, policy[0], policy[1], file, os.Args[1:], strings.Join(os.Environ(), "\n"))
	if err := os.WriteFile(os.Args[1]+".part", []byte(out), 0o600); err != nil {
		os.Exit(90)
	}
	os.Rename(os.Args[1]+".part", os.Args[1])
	if mode == "wait" {
		waitFor(os.Args[1]+".stop", 2*time.Minute)
		if os.WriteFile(os.Args[1]+".done", nil, 0o600) != nil {
			os.Exit(91)
		}
	}
	os.Exit(37)
}
