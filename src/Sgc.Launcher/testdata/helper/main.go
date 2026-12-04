// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Stands in for the managed helper in the launcher's tests: writes down what it was given
// to the file named by its first argument, then ends with 37. With "wait" it starts a
// program of its own first (itself, "sleep") and waits; with "handle <n>" it says which
// file, if any, handle n is in this process.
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

func main() {
	if len(os.Args) > 1 && os.Args[1] == "sleep" {
		time.Sleep(time.Minute)
		return
	}
	var policy [3]uint32 // extension points, image loads, as Windows has them for this process
	get := kernel32.NewProc("GetProcessMitigationPolicy")
	me, _ := syscall.GetCurrentProcess()
	get.Call(uintptr(me), 6, uintptr(unsafe.Pointer(&policy[0])), 4)
	get.Call(uintptr(me), 10, uintptr(unsafe.Pointer(&policy[1])), 4)
	exe, _ := os.Executable()
	cwd, _ := os.Getwd()
	child, file := 0, ""
	if len(os.Args) > 2 && os.Args[2] == "wait" {
		c := exec.Command(exe, "sleep")
		if c.Start() == nil {
			child = c.Process.Pid
		}
	}
	if len(os.Args) > 3 && os.Args[2] == "handle" {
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
	if len(os.Args) > 2 && os.Args[2] == "wait" {
		time.Sleep(2 * time.Minute)
	}
	os.Exit(37)
}
