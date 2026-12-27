"""Offline checks. Never import a real serial driver or connect to hardware."""
import contextlib
import hashlib
import io
from pathlib import Path
import struct
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch
import zlib

from flasher import flash


def sample():
    return flash.Settings("测试 Lab", "*" * 12, "192.0.2.8", 6000, 64, 12)


class InputTests(unittest.TestCase):
    def test_format(self):
        settings = sample()
        raw = settings.encode()
        self.assertEqual(len(raw), 132)
        self.assertEqual(struct.unpack_from("<8sHHH", raw), (b"SD2CFG01", 6000, 64, 12))
        self.assertEqual(raw[14:47].rstrip(b"\0"), settings.ssid.encode())
        self.assertEqual(raw[47:112].rstrip(b"\0"), settings.password.encode())
        self.assertEqual(raw[112:128].rstrip(b"\0"), settings.host.encode())
        self.assertEqual(raw[-4:], struct.pack("<I", zlib.crc32(raw[:-4])))
        self.assertNotIn(settings.password, repr(settings))
        self.assertNotIn(settings.ssid, repr(settings))

    def test_validation(self):
        for value in ["", "字" * 11, "x\0y", "bad\nname"]:
            self.assertRaises(ValueError, flash.validate_ssid, value)
        self.assertEqual(flash.validate_ssid(" " + "字" * 10 + " "), " " + "字" * 10 + " ")
        for value in ["a" * 7, "z" * 64, "x" * 65, "x" * 12 + "\0"]:
            self.assertRaises(ValueError, flash.validate_password, value)
        for value in ["", "a" * 8, "f" * 64, " &%$\"'\\! "]:
            self.assertEqual(flash.validate_password(value), value)
        for value in ["0.0.0.0", "127.0.0.1", "224.0.0.1", "::1", "example.com", "192.0.2.256"]:
            self.assertRaises(ValueError, flash.validate_host, value)
        for value in ["0", "-1", "65536", "1.1", "100000", "1e2"]:
            self.assertRaises(ValueError, flash.number, value, 65535)
        self.assertEqual(flash.number("65535", 65535), 65535)
        self.assertRaises(ValueError, flash.number, "10000", 9999)

    def test_retry_defaults_and_hidden_password(self):
        out = io.StringIO()
        with patch("builtins.input", side_effect=["测试 Lab", "invalid", "192.0.2.8", "", "", ""]), \
             patch("getpass.getpass", side_effect=["x", sample().password]), contextlib.redirect_stdout(out):
            settings = flash.prompt_settings()
        self.assertEqual((settings.port, settings.ram, settings.vram), (5487, 32, 24))
        self.assertNotIn(sample().password, out.getvalue())

    def test_cancel_without_accessing_serial(self):
        port = SimpleNamespace(device="COM8", vid=flash.CH340[0], pid=flash.CH340[1])
        drivers = {"esptool": object(), "serial.tools.list_ports": SimpleNamespace(comports=lambda: [port])}
        with patch.dict(sys.modules, drivers), patch.object(sys, "argv", ["flash.py"]), \
             patch.object(flash, "prompt_settings", return_value=sample()), \
             patch.object(flash, "connect") as connect, patch("builtins.input", side_effect=["", "no"]), \
             contextlib.redirect_stdout(io.StringIO()):
            flash.main()
            connect.assert_not_called()

    def test_ports(self):
        unknown = SimpleNamespace(device="COM1", vid=None, pid=None)
        self.assertRaises(RuntimeError, flash.select_port, [unknown])
        ports = [SimpleNamespace(device=p, vid=0x1A86, pid=0x7523) for p in ["COM4", "COM3"]]
        with patch("builtins.input", side_effect=["", "3", "2"]), contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(flash.select_port(ports + [unknown]), "COM4")

    def test_reject_changed_firmware(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / flash.IMAGE.name
            path.write_bytes(flash.IMAGE.read_bytes() + b"x")
            path.with_suffix(".sha256").write_bytes(flash.IMAGE.with_suffix(".sha256").read_bytes())
            self.assertRaises(ValueError, flash.load_image, path)


class MemoryDevice:
    def __init__(self, image):
        self.data = bytearray(b"\xff" * flash.FLASH_SIZE)
        self.data[:flash.SECTOR] = image[:flash.SECTOR]
        self.data[flash.CONFIG_ADDRESS-8:flash.CONFIG_ADDRESS] = b"old-data"
        self.data[-8:] = b"preserve"
        self.writes = []
        self.size = "4MB"
        self.corrupt = False
        self.ESP_CMDS = {"READ_FLASH": 1}

    def check_command(self, name, command, args):
        start, length, frame, window = struct.unpack("<IIII", args)
        assert frame == 512 and length == 8192 and window == 1
        block = self.data[start:start+length]
        self.frames = iter([block[i:i+frame] for i in range(0, length, frame)] + [hashlib.md5(block).digest()])

    def read(self):
        return next(self.frames)

    def write(self, count):
        assert len(count) == 4

    def flash_md5sum(self, start, length):
        return flash.md5(self.data[start:start+length])

    def detect_flash_size(self, dev):
        return self.size

    def write_flash(self, dev, chunks, **kwargs):
        for start, data in chunks:
            self.writes.append((start, len(data)))
            self.data[start:start+len(data)] = data
        if self.corrupt:
            self.data[-1] ^= 1


class FlashTests(unittest.TestCase):
    def setUp(self):
        self.image = flash.load_image(flash.IMAGE)
        self.dev = MemoryDevice(self.image)
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name)

    def run_flash(self, settings=None):
        with contextlib.redirect_stdout(io.StringIO()):
            flash.program(self.dev, self.dev, self.image, (settings or sample()).encode(), self.folder)

    def test_update_backup_and_repeat(self):
        original = bytes(self.dev.data)
        self.run_flash()
        [backup] = self.folder.glob("*/sd2-backup.bin")
        self.assertEqual(backup.read_bytes(), original)
        self.assertEqual(backup.with_name("SHA256SUMS").read_text().split()[0], hashlib.sha256(original).hexdigest())
        self.assertEqual(self.dev.data[:len(self.image)], self.image)
        self.assertEqual(self.dev.data[flash.CONFIG_ADDRESS:flash.CONFIG_ADDRESS+132], sample().encode())
        self.assertEqual(self.dev.data[flash.APP_END:], original[flash.APP_END:])
        self.assertNotIn(b"old-data", self.dev.data)
        self.run_flash()
        self.assertEqual(self.dev.writes, [(4096, 0x7f000)])
        self.run_flash(flash.Settings("Lab", "", "192.0.2.10", 5487, 128, 32))
        self.assertEqual(self.dev.writes[-1], (0x7f000, 4096))
        self.assertEqual(len(list(self.folder.glob("*/sd2-backup.bin"))), 3)

    def test_reject_size_and_boot_changes(self):
        self.dev.size = "2MB"
        self.assertRaises(RuntimeError, self.run_flash)
        self.dev.size = "4MB"
        self.dev.data[0] ^= 1
        self.assertRaises(RuntimeError, self.run_flash)
        self.assertFalse(self.dev.writes)

    def test_backup_failure_before_write(self):
        with patch.object(self.dev, "flash_md5sum", side_effect=[flash.md5(self.image[:4096])] +
                          [flash.md5(b"\xff" * 65536)] * 64 + ["bad"]):
            self.assertRaises(RuntimeError, self.run_flash)
        self.assertFalse(self.dev.writes)
        with patch.object(Path, "read_bytes", return_value=b"corrupt"):
            self.assertRaises(RuntimeError, self.run_flash)
        self.assertFalse(self.dev.writes)

    def test_detect_corruption_outside_app(self):
        self.dev.corrupt = True
        self.assertRaisesRegex(RuntimeError, "写入后", self.run_flash)
        self.assertTrue(list(self.folder.glob("*/sd2-backup.bin")))


if __name__ == "__main__":
    unittest.main()
