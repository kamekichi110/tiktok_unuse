// ffmpeg-app.js の純粋関数＋引数生成を、システムffmpegで実パイプラインとして検証する。
// wasm/ブラウザ自体は検証しない（実ブラウザ確認は別途必要）。
// 使い方: node tools/test-ffmpeg-app.mjs （要 ffmpeg/ffprobe、作業用に /tmp を使用）
import { execFileSync, spawnSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { mkdtempSync, readFileSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const webDir = join(dirname(fileURLToPath(import.meta.url)), '..');
const require = createRequire(import.meta.url);
const app = require(join(webDir, 'ffmpeg-app.js'));
const core = require(join(webDir, 'frameprotect.js'));
const ctx = {};
vm.runInNewContext(readFileSync(join(webDir, 'perm-tables.js'), 'utf8') +
  ';this.PERM_TABLES = PERM_TABLES;', ctx);
const PERM_TABLES = ctx.PERM_TABLES;

const dir = mkdtempSync(join(tmpdir(), 'fp-ffmpeg-test-'));
const ff = (args, okFail = false) => {
  const r = spawnSync('ffmpeg', args, { encoding: 'buffer', maxBuffer: 1 << 28 });
  if (!okFail && r.status !== 0) throw new Error('ffmpeg失敗: ' + args.join(' ') + '\n' + r.stderr);
  return r;
};
let pass = 0;
const check = (name, cond, extra = '') => {
  console.log(`${cond ? 'OK ' : 'NG '} ${name} ${extra}`);
  if (!cond) process.exitCode = 1; else pass++;
};

try {
  // テスト動画: 720x1280 30fps 2秒 + 音声
  const input = join(dir, 'input.mp4');
  ff(['-hide_banner', '-loglevel', 'error',
    '-f', 'lavfi', '-i', 'testsrc2=size=720x1280:rate=30:duration=2',
    '-f', 'lavfi', '-i', 'sine=frequency=440:sample_rate=48000:duration=2',
    '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-ac', '1', '-ar', '48000', '-shortest', '-y', input]);

  // probe解析（ffmpeg -i ログ）
  const probe = ff(['-hide_banner', '-i', input], true);
  const info = app.parseProbe(probe.stderr.toString());
  check('parseProbe 解像度/fps/音声', info.width === 720 && info.height === 1280 &&
    info.fps === 30 && info.audio === true, JSON.stringify(info));
  check('parseProbe 音声詳細(48kHzモノラル)', info.audioCodec === 'aac' &&
    info.audioSampleRate === 48000 && info.audioChannels === 1, JSON.stringify(info));
  check('parseProbe 長さ', Math.abs(info.duration - 2) < 0.2, String(info.duration));
  // 回転・奇数寸法の単体確認
  const rot = app.parseProbe('Duration: 00:00:10.00\n Stream #0:0: Video: h264, 721x1281, 30 fps\n rotation of -90.00 degrees\n');
  check('parseProbe 回転+偶数化', rot.width === 1280 && rot.height === 720, JSON.stringify(rot));

  const { W, H, fps } = { W: info.width, H: info.height, fps: info.fps };
  const totalFrames = Math.round(info.duration * fps);
  const tailFrames = Math.round(fps * app.TAIL_SECONDS);
  const perChunk = app.framesPerChunk(W, H);
  const chunks = app.planChunks(totalFrames, perChunk);
  check('チャンク計画', chunks.reduce((a, c) => a + c.frames, 0) === totalFrames &&
    perChunk * W * H * 3 <= 48 * 1024 * 1024 + W * H * 3,
    `perChunk=${perChunk} chunks=${chunks.length}`);

  const { bits, hex } = await core.bitsOf('creator', 'tiktok');
  // カード相当の単色フレーム（描画はブラウザ側のため代替）＋埋め込み
  const cardImg = new Uint8ClampedArray(W * H * 4);
  for (let i = 0; i < W * H; i++) { cardImg.set([18, 18, 24, 255], i * 4); }
  const compat = core.embedFrame(cardImg, W, H, bits, 'normal', PERM_TABLES).compat;
  const cardRaw = app.rgbaToRgb24(cardImg, W, H);
  check('カード埋め込み互換', compat === true);

  const segNames = [];
  let actual = 0;
  for (let ci = 0; ci < chunks.length; ci++) {
    const ch = chunks[ci];
    const rawPath = join(dir, 'chunk.raw');
    ff(app.extractArgs(input, ch.startFrame / fps, ch.frames, fps, W, H, rawPath));
    const raw = readFileSync(rawPath);
    const frameBytes = W * H * 3;
    const got = Math.floor(raw.length / frameBytes);
    check(`チャンク${ci} フレーム数`, got === ch.frames, `${got}/${ch.frames}`);
    for (let i = 0; i < got; i++) {
      app.embedRgb24Frame(raw, i * frameBytes, W, H, bits, 'normal', PERM_TABLES, core.embedFrame);
    }
    const head = ci === 0 ? app.HEAD_FRAMES : 0;
    const tail = ci === chunks.length - 1 ? tailFrames : 0;
    const segRaw = Buffer.alloc((head + got + tail) * frameBytes);
    for (let i = 0; i < head; i++) segRaw.set(cardRaw, i * frameBytes);
    raw.copy(segRaw, head * frameBytes, 0, got * frameBytes);
    for (let i = 0; i < tail; i++) segRaw.set(cardRaw, (head + got + i) * frameBytes);
    const segRawPath = join(dir, 'seg.raw');
    writeFileSync(segRawPath, segRaw);
    const segName = `seg${String(ci).padStart(4, '0')}.mp4`;
    ff(app.encodeSegmentArgs(segRawPath, W, H, fps, join(dir, segName)));
    segNames.push(segName); actual += got;
  }

  const listPath = join(dir, 'list.txt');
  writeFileSync(listPath, segNames.map(n => `file '${join(dir, n)}'`).join('\n') + '\n');
  const totalSec = (app.HEAD_FRAMES + actual + tailFrames) / fps;
  const decl = app.declarationText('creator', 'tiktok', hex, core.DEFAULT_QR_URL);
  const output = join(dir, 'output.mp4');
  ff(app.finalArgs(listPath, input, info.audio, app.HEAD_FRAMES, fps, totalSec, decl, output));

  const probeOut = execFileSync('ffprobe', ['-v', 'error', '-show_entries',
    'stream=codec_type,codec_name,sample_rate,channels,bit_rate', '-show_entries', 'format=duration:format_tags=title,ai_training',
    '-of', 'default=noprint_wrappers=1', output]).toString();
  console.log(probeOut.trim());
  check('出力 h264+aac', /codec_name=h264/.test(probeOut) && /codec_name=aac/.test(probeOut));
  check('出力音声 44.1kHz/ステレオへ正規化', /sample_rate=44100/.test(probeOut) &&
    /channels=2/.test(probeOut), probeOut.replace(/\n/g, ' '));
  const aBitrate = +(probeOut.match(/codec_name=aac[\s\S]*?bit_rate=(\d+)/) || [])[1];
  check('出力音声ビットレート概ね128kbps以下', aBitrate <= 160000, `${aBitrate}`);
  const outDur = parseFloat(probeOut.match(/duration=([\d.]+)/)[1]);
  check('出力長さ ≈ 入力+1.1秒', Math.abs(outDur - (2 + (app.HEAD_FRAMES + tailFrames) / fps)) < 0.25,
    `${outDur}s`);
  check('メタデータ ai_training', /ai_training=prohibited/.test(probeOut) ||
    /TAG:ai_training=prohibited/.test(probeOut));

  // 中間フレーム（カード後1秒地点）を抽出して復号
  const framePath = join(dir, 'frame.raw');
  ff(['-hide_banner', '-loglevel', 'error', '-ss', '1.1', '-i', output,
    '-frames:v', '1', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-y', framePath]);
  const fr = readFileSync(framePath);
  const rgba = new Uint8ClampedArray(W * H * 4);
  for (let i = 0; i < W * H; i++) {
    rgba.set([fr[i * 3], fr[i * 3 + 1], fr[i * 3 + 2], 255], i * 4);
  }
  const dec = core.decodeFrame(rgba, W, H, PERM_TABLES);
  const match = dec.bits.reduce((a, b, i) => a + (b === bits[i] ? 1 : 0), 0);
  check('再エンコード後ウォーターマーク復号', match === 32, `${match}/32bit id=${hex}`);

  // --- Safari系音声欠落対策の追加検証 ---
  const fa = app.finalArgs('list.txt', input, true, app.HEAD_FRAMES, fps, totalSec, decl, 'x.mp4');
  check('finalArgs AAC-LC/44.1kHz/ステレオ/128k明示',
    ['aac_low', '44100', '128k'].every(v => fa.includes(v)) &&
    fa.join(' ').includes('aresample=44100'), fa.join(' '));
  check('parseVolumeLog 無音/通常',
    app.parseVolumeLog('mean_volume: -inf dB') === -Infinity &&
    app.parseVolumeLog('mean_volume: -21.3 dB') === -21.3 &&
    app.parseVolumeLog('no volume here') === null);

  // volumedetect: 音声あり出力は無音でない
  const vol = ff(app.volumeDetectArgs(output), true);
  const meanVol = app.parseVolumeLog(vol.stderr.toString());
  check('volumedetect 音声あり出力は無音でない', meanVol !== null && meanVol > -90,
    `${meanVol}dB`);

  // WAV経由フォールバック経路
  const wavPath = join(dir, 'audio.wav');
  ff(app.extractAudioArgs(input, Math.round(app.HEAD_FRAMES / fps * 1000), totalSec, wavPath));
  const wavOut = join(dir, 'output_wav.mp4');
  ff(app.finalArgs(listPath, input, true, app.HEAD_FRAMES, fps, totalSec, decl, wavOut,
    { audioMode: 'wav', wavFile: wavPath }));
  const wavProbe = execFileSync('ffprobe', ['-v', 'error', '-show_entries',
    'stream=codec_name,sample_rate,channels', '-of', 'csv', wavOut]).toString();
  check('WAV経由フォールバックでもAAC 44.1kHz/ステレオ',
    /aac,44100,2/.test(wavProbe), wavProbe.replace(/\n/g, ' '));

  // 無音トラック最終手段: トラックは存在し、volumedetectで無音と判定できる
  const silentOut = join(dir, 'output_silent.mp4');
  ff(app.finalArgs(listPath, input, true, app.HEAD_FRAMES, fps, totalSec, decl, silentOut,
    { audioMode: 'silent' }));
  const silentProbe = app.parseProbe(ff(['-hide_banner', '-i', silentOut], true).stderr.toString());
  const silentVol = app.parseVolumeLog(ff(app.volumeDetectArgs(silentOut), true).stderr.toString());
  check('無音フォールバックはAACトラックあり+無音検出可能',
    silentProbe.audio === true && silentProbe.audioCodec === 'aac' &&
    (silentVol === -Infinity || silentVol < -90),
    `audio=${silentProbe.audio} vol=${silentVol}`);

  console.log(`\n${pass} checks passed. output kept in ${dir} (削除されます)`);
} finally {
  rmSync(dir, { recursive: true, force: true });
}
