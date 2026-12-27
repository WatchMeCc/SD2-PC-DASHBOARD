"""SD2-PC-DASHBOARD provisioning. Keep personalized bytes in memory only."""
import argparse
from dataclasses import dataclass, field
from datetime import datetime
import getpass
import hashlib
import ipaddress
import os
from pathlib import Path
import re
import struct
import sys
import tempfile
import warnings
import zlib

IMAGE = Path(__file__).resolve().parents[1] / "firmware" / "SD2-PC-DASHBOARD.bin"
BACKUPS = Path.home() / ".sd2-pc-dashboard" / "backups"
CH340 = (0x1A86, 0x7523)
FLASH_SIZE = 4 * 1024 * 1024
SECTOR = 4096
CONFIG_ADDRESS = 0x7F000
APP_END = CONFIG_ADDRESS + SECTOR


@dataclass(frozen=True)
class Settings:
    ssid: str = field(repr=False)
    password: str = field(repr=False)
    host: str
    port: int
    ram: int
    vram: int

    def encode(self):
        # DeviceConfig.h uses this little-endian layout, including the NUL terminators.
        payload = struct.pack("<8sHHH33s65s16s", b"SD2CFG01", number(str(self.port), 65535),
                              number(str(self.ram), 9999), number(str(self.vram), 9999),
                              validate_ssid(self.ssid).encode(), validate_password(self.password).encode(),
                              validate_host(self.host).encode("ascii"))
        return payload + struct.pack("<I", zlib.crc32(payload))


def validate_ssid(value):
    if not 1 <= len(value.encode()) <= 32 or any(c in value for c in "\r\n\0"):
        raise ValueError("Wi-Fi 名称须为 1–32 个 UTF-8 字节，不能含换行或空字符。")
    return value


def validate_password(value):
    if value and not (re.fullmatch(r"[ -~]{8,63}", value) or re.fullmatch(r"[0-9a-fA-F]{64}", value)):
        raise ValueError("密码须为 8–63 个可打印 ASCII 字符或 64 位十六进制 PSK，开放网络直接回车。")
    return value


def validate_host(value):
    try:
        address = ipaddress.IPv4Address(value.strip())
        if not (address.is_loopback or address.is_multicast or address.is_reserved or
                address.is_unspecified or address.packed[0] == 0):
            return str(address)
    except ipaddress.AddressValueError:
        pass
    raise ValueError("请输入 PC 的局域网 IPv4 地址，不能填 localhost、监听通配地址或网址。")


def number(value, maximum):
    value = value.strip()
    if value.isascii() and value.isdecimal() and len(value) <= 5 and 1 <= int(value) <= maximum:
        return int(value)
    raise ValueError(f"请输入 1–{maximum} 之间的整数。")


def ask(label, validate, default=None, secret=False):
    prompt = label + (f" [{default}]" if default is not None else "") + "："
    while True:
        if secret:
            with warnings.catch_warnings():
                # Never fall back to the echoing stdin implementation.
                warnings.simplefilter("error", getpass.GetPassWarning)
                raw = getpass.getpass(prompt)
        else:
            raw = input(prompt)
        try:
            return validate(str(default) if raw == "" and default is not None else raw)
        except ValueError as exc:
            print(exc)


def prompt_settings():
    return Settings(
        ask("2.4 GHz Wi-Fi 名称（SSID）", validate_ssid),
        ask("Wi-Fi 密码（不回显，开放网络直接回车）", validate_password, secret=True),
        ask("运行托盘程序的 Windows PC 的 IPv4 地址", validate_host),
        ask("PC 服务端口", lambda s: number(s, 65535), 5487),
        ask("物理内存总容量（GiB）", lambda s: number(s, 9999), 32),
        ask("独立显存总容量（GiB）", lambda s: number(s, 9999), 24),
    )


def load_image(path):
    image = path.read_bytes()
    expected = path.with_suffix(".sha256").read_text(encoding="ascii").split()
    if (expected != [hashlib.sha256(image).hexdigest(), path.name]
            or not SECTOR < len(image) <= CONFIG_ADDRESS or image[:4] != bytes.fromhex("e9020240")
            or image[SECTOR] != 0xe9 or b"SD2-PC-DASHBOARD boot" not in image):
        raise ValueError("固件校验失败，请重新下载完整项目。")
    return image


def select_port(ports):
    devices = sorted({p.device for p in ports if (p.vid, p.pid) == CH340})
    if not devices:
        raise RuntimeError("未发现 CH340（1A86:7523）。请检查 USB 数据线和串口驱动。")
    for i, name in enumerate(devices, 1):
        print(f"  {i}. {name}")
    index = ask("选择 SD2 的串口编号", lambda s: number(s, len(devices)), 1 if len(devices) == 1 else None)
    return devices[index-1]


def md5(data):
    # The ESP8266 flasher stub reports this checksum for transfer verification.
    return hashlib.md5(data).hexdigest()


def read_block(dev, start):
    # Bound the CH340 receive queue to one 512-byte frame, even on slow USB hubs.
    size, frame = 8192, 512
    for _ in range(3):
        dev.check_command("read flash", dev.ESP_CMDS["READ_FLASH"],
                          struct.pack("<IIII", start, size, frame, 1))
        data = bytearray()
        for count in range(frame, size + 1, frame):
            data.extend(dev.read())
            dev.write(struct.pack("<I", count))
        checksum = dev.read()
        if len(data) == size and hashlib.md5(data).digest() == checksum:
            return data
    raise RuntimeError("串口读取不稳定，已停止。请换 USB 数据线或端口后重试。")


def backup(dev, directory):
    print("正在备份全部 4 MiB 闪存并核对数据，可能需要几分钟。请勿断电。")
    data = bytearray()
    page = 65536
    blank = b"\xff" * page
    empty_sum = md5(blank)
    for start in range(0, FLASH_SIZE, page):
        if dev.flash_md5sum(start, page) == empty_sum:
            data.extend(blank)
        else:
            for offset in range(start, start + page, 8192):
                data.extend(read_block(dev, offset))
        print(f"\r已读取 {len(data) // 1024} / 4096 KiB", end="", flush=True)
    print()
    if len(data) != FLASH_SIZE or dev.flash_md5sum(0, FLASH_SIZE) != md5(data):
        raise RuntimeError("整片备份校验失败，未写入。")
    directory.mkdir(parents=True, exist_ok=True, mode=0o700)
    folder = Path(tempfile.mkdtemp(prefix=datetime.now().strftime("%Y%m%d-%H%M%S-"), dir=directory))
    path = folder / "sd2-backup.bin"
    with path.open("xb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    if path.read_bytes() != data:
        raise RuntimeError("本地备份回读失败，未写入。")
    (folder / "SHA256SUMS").write_text(f"{hashlib.sha256(data).hexdigest()}  {path.name}\n", encoding="ascii")
    print(f"备份已校验，请妥善保管，切勿上传。\n{path}")
    return data


def program(dev, tool, image, config, directory):
    if tool.detect_flash_size(dev) != "4MB":
        raise RuntimeError("仅支持 4 MiB 闪存，未写入。")
    if dev.flash_md5sum(0, SECTOR) != md5(image[:SECTOR]):
        raise RuntimeError("引导扇区与支持的 SD2 版本不匹配，未写入。请勿强刷。")
    before = backup(dev, directory)
    if before[:SECTOR] != image[:SECTOR]:
        raise RuntimeError("备份与引导扇区不符，未写入。")
    # Clear stale bytes from a previous, longer sketch. Never touch the boot sector,
    # filesystem, EEPROM or SDK settings. If only settings changed, write one sector.
    target = image.ljust(CONFIG_ADDRESS, b"\xff") + config.ljust(SECTOR, b"\xff")
    if target == before[:APP_END]:
        print("固件和配置已是最新，无需写入。")
        return
    start = CONFIG_ADDRESS if before[:CONFIG_ADDRESS] == target[:CONFIG_ADDRESS] else SECTOR
    print("正在写入，请勿拔线或关闭窗口。")
    tool.write_flash(dev, [(start, target[start:])], compress=True, flash_size="keep")
    if dev.flash_md5sum(0, FLASH_SIZE) != md5(target + before[APP_END:]):
        raise RuntimeError("写入后整片校验失败。请保留备份，检查连接后重试。")
    print("写入完成，固件、配置和保留区域均已校验。")


def connect(tool, port, image, config):
    dev = tool.detect_chip(port)
    try:
        if dev.CHIP_NAME != "ESP8266":
            raise RuntimeError("芯片不是 ESP8266，未写入。")
        dev = dev.run_stub()
        dev._port.timeout = 3
        tool.attach_flash(dev)
        program(dev, tool, image, config, BACKUPS)
    finally:
        try:
            dev.hard_reset()
        finally:
            dev._port.close()


def main():
    parser = argparse.ArgumentParser(description="SD2-PC-DASHBOARD 刷写向导")
    parser.add_argument("--dry-run", action="store_true", help="只检查固件和输入，不访问串口")
    args = parser.parse_args()
    os.umask(0o077)
    image = load_image(IMAGE)
    print("SD2-PC-DASHBOARD | ESP8266EX · 4 MiB · ST7789 240×240 · CH340")
    if not args.dry_run:
        import esptool
        from serial.tools.list_ports import comports
        port = select_port(comports())
    settings = prompt_settings()
    config = settings.encode()
    print(f"PC {settings.host}:{settings.port} ｜ 内存 {settings.ram} GiB ｜ 显存 {settings.vram} GiB")
    if args.dry_run:
        print("固件和输入检查通过。未连接设备，未保存配置。")
        return
    print(f"即将在 {port} 上备份并更新 SD2。请核对硬件版本和接线，其他设备请取消。")
    if input("输入 FLASH 确认，其他输入取消：").strip() != "FLASH":
        print("已取消，未连接设备。")
        return
    if not any(p.device == port and (p.vid, p.pid) == CH340 for p in comports()):
        raise RuntimeError("串口已变化，请重新选择设备。")
    try:
        connect(esptool, port, image, config)
    except esptool.FatalError:
        raise RuntimeError("串口通信或写入失败，请检查接线、端口占用和供电。已有备份请保留。") from None


if __name__ == "__main__":
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        sys.exit("\n操作中断。若已开始写入，请保留备份并重新刷写。")
    except getpass.GetPassWarning:
        sys.exit("当前终端不能隐藏密码，请用系统终端启动。")
    except ImportError:
        sys.exit("串口组件不可用，请用 Flash.command 或 Flash.cmd 启动。")
    except (OSError, ValueError, RuntimeError) as exc:
        sys.exit(f"刷写停止。{exc}")
