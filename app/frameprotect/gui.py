#!/usr/bin/env python3
"""FrameProtect GUI（Windows exe のエントリポイント／最小案）

- tkinter（標準ライブラリのみ）で実装。追加依存なし。
- 動画ファイルをドラッグ＆ドロップ（tkinterdnd2 があれば有効）、
  または「ファイルを選ぶ」ボタン、または exe へのドロップ（argv）で指定。
- 作成者名 / 投稿先 / 強度 / QR URL を入力して「処理開始」。
- 処理本体は protect.py をサブプロセス実行し、進捗は不定形プログレスバー
  ＋経過時間＋ログ表示（protect.py はフレーム単位の進捗を出さないため）。
- exe 化時（PyInstaller）はこのファイルがエントリ。--cli を付けると
  protect.py の CLI として振る舞う（GUI からの自己呼び出しにも使う）。

  FrameProtect.exe --cli input.mp4 output.mp4 --creator 名前
"""
import os
import queue
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

VIDEO_EXTS = (".mp4", ".mov", ".mkv", ".webm", ".avi", ".m4v")


def default_output(src):
    base, _ = os.path.splitext(src)
    return base + "_protected.mp4"


def build_command(src, dst, creator, platform, strength, qr_url):
    """protect.py 実行コマンドを組み立てる（GUI/テスト共用）。"""
    if getattr(sys, "frozen", False):
        cmd = [sys.executable, "--cli"]
    else:
        cmd = [sys.executable, os.path.join(HERE, "protect.py")]
    cmd += [src, dst, "--creator", creator or "creator",
            "--platform", platform or "tiktok", "--strength", strength]
    if qr_url:
        cmd += ["--qr-url", qr_url]
    return cmd


def run_cli(argv):
    import protect
    sys.argv = ["protect.py"] + argv
    protect.main()


class App:
    def __init__(self, root, initial_files=()):
        import tkinter as tk
        from tkinter import filedialog, messagebox, ttk

        from frameprotect_core import DEFAULT_QR_URL, STRENGTHS

        self.tk, self.ttk = tk, ttk
        self.filedialog, self.messagebox = filedialog, messagebox
        self.root = root
        root.title("FrameProtect — AI学習禁止宣言＋ウォーターマーク")
        root.minsize(560, 460)

        pad = {"padx": 10, "pady": 4}
        frm = ttk.Frame(root)
        frm.pack(fill="both", expand=True, **pad)
        frm.columnconfigure(1, weight=1)

        ttk.Label(frm, text="動画ファイル（ドラッグ＆ドロップ可）").grid(
            row=0, column=0, columnspan=3, sticky="w", **pad)
        self.src_var = tk.StringVar(value=initial_files[0] if initial_files else "")
        src_entry = ttk.Entry(frm, textvariable=self.src_var)
        src_entry.grid(row=1, column=0, columnspan=2, sticky="ew", **pad)
        ttk.Button(frm, text="ファイルを選ぶ", command=self.choose).grid(
            row=1, column=2, **pad)
        self._enable_dnd(src_entry)

        ttk.Label(frm, text="出力先").grid(row=2, column=0, sticky="w", **pad)
        self.dst_var = tk.StringVar(
            value=default_output(initial_files[0]) if initial_files else "")
        ttk.Entry(frm, textvariable=self.dst_var).grid(
            row=2, column=1, sticky="ew", **pad)
        ttk.Button(frm, text="変更", command=self.choose_dst).grid(
            row=2, column=2, **pad)

        ttk.Label(frm, text="作成者名").grid(row=3, column=0, sticky="w", **pad)
        self.creator_var = tk.StringVar()
        ttk.Entry(frm, textvariable=self.creator_var).grid(
            row=3, column=1, sticky="ew", **pad)
        ttk.Label(frm, text="（カナリアIDの種）").grid(row=3, column=2, sticky="w", **pad)

        ttk.Label(frm, text="投稿先").grid(row=4, column=0, sticky="w", **pad)
        self.platform_var = tk.StringVar(value="tiktok")
        ttk.Combobox(frm, textvariable=self.platform_var,
                     values=["tiktok", "youtube", "niconico", "x", "instagram"]
                     ).grid(row=4, column=1, sticky="ew", **pad)
        ttk.Label(frm, text="（投稿先ごとに変えると流出元特定可）").grid(
            row=4, column=2, sticky="w", **pad)

        ttk.Label(frm, text="強度").grid(row=5, column=0, sticky="w", **pad)
        self.strength_var = tk.StringVar(value="normal")
        ttk.Combobox(frm, textvariable=self.strength_var, state="readonly",
                     values=list(STRENGTHS)).grid(row=5, column=1, sticky="ew", **pad)
        ttk.Label(frm, text="weak=画質優先 / strong=耐性優先").grid(
            row=5, column=2, sticky="w", **pad)

        ttk.Label(frm, text="QRの飛び先").grid(row=6, column=0, sticky="w", **pad)
        self.qr_var = tk.StringVar(value=DEFAULT_QR_URL)
        ttk.Entry(frm, textvariable=self.qr_var).grid(
            row=6, column=1, columnspan=2, sticky="ew", **pad)

        self.start_btn = ttk.Button(frm, text="処理開始", command=self.start)
        self.start_btn.grid(row=7, column=0, columnspan=3, pady=10)

        self.bar = ttk.Progressbar(frm, mode="indeterminate")
        self.bar.grid(row=8, column=0, columnspan=3, sticky="ew", **pad)
        self.status_var = tk.StringVar(value="待機中")
        ttk.Label(frm, textvariable=self.status_var).grid(
            row=9, column=0, columnspan=3, sticky="w", **pad)

        self.log = tk.Text(frm, height=8, state="disabled")
        self.log.grid(row=10, column=0, columnspan=3, sticky="nsew", **pad)
        frm.rowconfigure(10, weight=1)

        ttk.Label(frm, text="※ AI学習を技術的に止めるものではありません。"
                            "意思表示＋来歴証明の多層防御です（README参照）",
                  foreground="#a33").grid(row=11, column=0, columnspan=3,
                                         sticky="w", **pad)
        self.queue = queue.Queue()
        self.proc = None
        self.started_at = None
        root.after(100, self._poll)

    # --- ドラッグ＆ドロップ（tkinterdnd2 があれば） ---
    def _enable_dnd(self, widget):
        try:
            from tkinterdnd2 import DND_FILES
            widget.drop_target_register(DND_FILES)
            widget.dnd_bind("<<Drop>>", self._on_drop)
            self.root.drop_target_register(DND_FILES)
            self.root.dnd_bind("<<Drop>>", self._on_drop)
        except Exception:
            pass  # なければボタン／exeへのドロップで代替

    def _on_drop(self, event):
        files = self.root.tk.splitlist(event.data)
        if files:
            self.set_src(files[0])

    def set_src(self, path):
        self.src_var.set(path)
        self.dst_var.set(default_output(path))

    def choose(self):
        path = self.filedialog.askopenfilename(
            title="動画ファイルを選ぶ",
            filetypes=[("動画", " ".join("*" + e for e in VIDEO_EXTS)),
                       ("すべてのファイル", "*.*")])
        if path:
            self.set_src(path)

    def choose_dst(self):
        path = self.filedialog.asksaveasfilename(
            title="出力先", defaultextension=".mp4",
            filetypes=[("MP4", "*.mp4")])
        if path:
            self.dst_var.set(path)

    # --- 処理実行 ---
    def start(self):
        src, dst = self.src_var.get().strip(), self.dst_var.get().strip()
        if not src or not os.path.isfile(src):
            self.messagebox.showerror("FrameProtect", "動画ファイルを指定してください。")
            return
        if not dst:
            dst = default_output(src)
            self.dst_var.set(dst)
        if os.path.abspath(src) == os.path.abspath(dst):
            self.messagebox.showerror("FrameProtect", "出力先が入力と同じです。")
            return
        cmd = build_command(src, dst, self.creator_var.get().strip(),
                            self.platform_var.get().strip(),
                            self.strength_var.get(), self.qr_var.get().strip())
        self._log("実行: " + " ".join(cmd))
        self.start_btn.state(["disabled"])
        self.bar.start(12)
        self.started_at = time.time()
        threading.Thread(target=self._worker, args=(cmd,), daemon=True).start()

    def _worker(self, cmd):
        kwargs = {}
        if os.name == "nt":
            kwargs["creationflags"] = subprocess.CREATE_NO_WINDOW
        try:
            self.proc = subprocess.Popen(
                cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                text=True, encoding="utf-8", errors="replace", **kwargs)
            for line in self.proc.stdout:
                self.queue.put(("log", line.rstrip()))
            self.queue.put(("done", self.proc.wait()))
        except Exception as e:  # ffmpeg未同梱など
            self.queue.put(("error", str(e)))

    def _poll(self):
        try:
            while True:
                kind, payload = self.queue.get_nowait()
                if kind == "log":
                    self._log(payload)
                elif kind == "done":
                    self._finish(payload == 0,
                                 "完了しました。" if payload == 0
                                 else f"失敗しました（終了コード {payload}）。ログを確認してください。")
                elif kind == "error":
                    self._finish(False, f"起動できませんでした: {payload}")
        except queue.Empty:
            pass
        if self.started_at is not None:
            self.status_var.set(f"処理中… {time.time() - self.started_at:.0f} 秒")
        self.root.after(100, self._poll)

    def _finish(self, ok, message):
        self.bar.stop()
        self.start_btn.state(["!disabled"])
        self.started_at = None
        self.status_var.set(message)
        self._log(message)
        if ok:
            self.messagebox.showinfo("FrameProtect", message)

    def _log(self, text):
        self.log.configure(state="normal")
        self.log.insert("end", text + "\n")
        self.log.see("end")
        self.log.configure(state="disabled")


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    if argv[:1] == ["--cli"]:
        run_cli(argv[1:])
        return
    files = [a for a in argv if os.path.isfile(a)]
    try:
        from tkinterdnd2 import TkinterDnD
        root = TkinterDnD.Tk()
    except Exception:
        import tkinter as tk
        root = tk.Tk()
    App(root, files)
    root.mainloop()


if __name__ == "__main__":
    main()
