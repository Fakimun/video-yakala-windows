// Video Yakala oynatıcısı — HLS yayınları hls.js ile, diğerleri tarayıcının kendi oynatıcısıyla oynatılır.
// Tüm yayın istekleri uygulamanın aracısından geçer (sitenin Referer / çerez bilgileriyle).
var v = document.getElementById('v'), O = null, hls = null, lastSent = 0, idleT = 0;
var subs = [], subSel = null, subOffset = 0, lastSubText = '', netRetry = 0, mediaRetry = 0;
var host = window.chrome && window.chrome.webview;
var BASE = 'http://oynatici.yerel/';
function send(o) { if (host) host.postMessage(o); }
function diag(t) { send({ cmd: 'diag', text: t }); }
function $(id) { return document.getElementById(id); }
function proxy(u) { return BASE + 'vekil?u=' + encodeURIComponent(u); }
function store(k, x) { try { localStorage.setItem(k, x); } catch (e) {} }
function stored(k) { try { return localStorage.getItem(k); } catch (e) { return null; } }
function esc(s) { var d = document.createElement('div'); d.textContent = s == null ? '' : s; return d.innerHTML; }
function toast(t) { var e = $('toast'); e.textContent = t; e.style.opacity = t ? 1 : 0; clearTimeout(toast.t); toast.t = setTimeout(function () { e.style.opacity = 0; }, 2200); }
function fmt(s) {
  s = Math.max(0, Math.floor(s || 0)); var h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60), x = s % 60;
  return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(x).padStart(2, '0');
}
function qName(h) {
  if (!h) return '';
  var std = [2160, 1440, 1080, 720, 576, 480, 360, 240, 144], best = std[0];
  std.forEach(function (s) { if (Math.abs(s - h) < Math.abs(best - h)) best = s; });
  return best + 'p';
}
function qTag(h) { return h >= 2000 ? '4K' : h >= 1000 ? 'Full HD' : h >= 700 ? 'HD' : 'SD'; }
var LANGS = { tr: 'Türkçe', tur: 'Türkçe', en: 'İngilizce', eng: 'İngilizce', de: 'Almanca', ger: 'Almanca', deu: 'Almanca', fr: 'Fransızca', fre: 'Fransızca', fra: 'Fransızca',
  es: 'İspanyolca', spa: 'İspanyolca', it: 'İtalyanca', ita: 'İtalyanca', ru: 'Rusça', rus: 'Rusça', ar: 'Arapça', ara: 'Arapça', ja: 'Japonca', jpn: 'Japonca',
  ko: 'Korece', kor: 'Korece', pt: 'Portekizce', por: 'Portekizce', nl: 'Felemenkçe', und: '' };
function langCode(x) { x = String(x || '').toLowerCase().split(/[-_]/)[0]; return x === 'tur' ? 'tr' : x === 'eng' ? 'en' : x; }
function nice(name, lang) {
  var n = String(name || '').trim(), l = String(lang || '').toLowerCase().split(/[-_]/)[0];
  if (n && n.length > 3 && !/^(audio|track|subtitle|sub|text|stereo)\s*\d*$/i.test(n)) return n;
  return LANGS[l] || LANGS[n.toLowerCase()] || n || (l ? l.toUpperCase() : 'Bilinmeyen');
}
function msg(title, text, buttons) {
  var e = $('msg');
  if (!title) { e.style.display = 'none'; return; }
  e.innerHTML = '<b></b><p></p>'; e.querySelector('b').textContent = title; e.querySelector('p').textContent = text || '';
  (buttons || []).forEach(function (b) { var x = document.createElement('button'); x.className = 'b ' + b[2]; x.textContent = b[0]; x.onclick = b[1]; e.appendChild(x); });
  e.style.display = 'block';
}
function errorBox(detail) {
  $('spin').style.display = 'none';
  msg('Video açılamadı', 'Sitenin video linkinin süresi dolmuş olabilir: sayfayı açıp videoyu yeniden başlatın, sonra İzle\'ye basın. ' +
      'Sorun sürerse "Raporu kopyala" ile ne olduğunu görebilirsiniz.' + (detail ? '  (' + detail + ')' : ''),
    [['Sayfayı aç', function () { send({ cmd: 'openPage' }); }, 'w'], ['Tekrar dene', function () { msg(''); begin(O.startAt || v.currentTime); }, 'g'],
     ['Raporu kopyala', function () { send({ cmd: 'report' }); toast('Tanılama raporu panoya kopyalandı'); }, 'g']]);
}

// ================= başlat (uygulama çağırır) =================
function start(o) {
  O = o;
  document.title = o.title || '';
  $('t').textContent = o.title || ''; $('st').textContent = o.site || '';
  try { var vol = parseFloat(stored('vol')); if (!isNaN(vol)) v.volume = vol; v.muted = stored('muted') === '1'; } catch (e) {}
  (o.subs || []).forEach(function (s) { addExtSub({ label: s.label, lang: s.lang, src: BASE + 'altyazi/' + s.i + '.vtt' }); });
  $('qbtn').style.display = ''; $('abtn').style.display = '';
  $('favbtn').style.display = o.canFav ? '' : 'none'; setFav(!!o.fav, true);
  if (o.ext === 'mpd') { msg('DASH yayını desteklenmiyor', 'Bu yayın türü (.mpd) açılamıyor. İzle düğmesine sağ tıklayıp başka bir adres seçin.'); return; }
  begin(o.startAt || 0);
  if (o.startAt > 30) toast('Kaldığınız yerden devam: ' + fmt(o.startAt));
  if (o.fullscreen) setTimeout(fullscreen, 300);
  buildAMenu(); buildQMenu();
}

function begin(at) {
  $('spin').style.display = 'block'; msg('');
  netRetry = 0; mediaRetry = 0;
  if (hls) { try { hls.destroy(); } catch (e) {} hls = null; }
  var isHls = O.ext === 'm3u8' || /\.m3u8(\?|$)/i.test(O.url);
  if (isHls && window.Hls && Hls.isSupported()) startHls(at);
  else startNative(at);
}

function startNative(at) {
  diag('oynatıcı: tarayıcının kendi oynatıcısı (' + (O.ext || '?') + ')');
  v.src = O.url;
  v.addEventListener('loadedmetadata', function f() {
    v.removeEventListener('loadedmetadata', f);
    if (at > 1 && isFinite(v.duration) && at < v.duration - 5) v.currentTime = at;
  });
  playNow();
}

function playNow() {
  var p = v.play();
  if (p && p.catch) p.catch(function () { $('spin').style.display = 'none'; msg('Başlatmak için tıklayın', '', [['▶ Oynat', function () { msg(''); v.play(); }, 'w']]); });
}

function startHls(at) {
  diag('oynatıcı: hls.js ' + Hls.version);
  hls = new Hls({
    enableWorker: true, startPosition: at > 1 ? at : -1,
    maxBufferLength: 40, maxMaxBufferLength: 90, backBufferLength: 30,
    capLevelToPlayerSize: true,          // otomatik kalitede pencereden büyük görüntü indirme (ekran kartı ve bant genişliği)
    abrEwmaDefaultEstimate: 3000000,     // ilk tahmin: düşük kaliteden başlayıp yavaş tırmanmasın
    subtitleDisplay: false, renderTextTracksNatively: true, enableWebVTT: true, enableCEA708Captions: true,
    manifestLoadingMaxRetry: 3, levelLoadingMaxRetry: 4, fragLoadingMaxRetry: 6,
    xhrSetup: function (xhr, url) { if (url.indexOf(BASE) !== 0) xhr.open('GET', proxy(url), true); }
  });
  hls.on(Hls.Events.MANIFEST_PARSED, function (e, d) {
    diag('liste okundu: ' + d.levels.length + ' kalite, ' + hls.audioTracks.length + ' ses, ' + hls.subtitleTracks.length + ' altyazı kanalı');
    applyQualityPref();
    chooseAudio();
    syncHlsSubs();
    buildQMenu(); buildAMenu();
    playNow();
  });
  hls.on(Hls.Events.AUDIO_TRACKS_UPDATED, function () { chooseAudio(); buildAMenu(); });
  hls.on(Hls.Events.AUDIO_TRACK_SWITCHED, function () { buildAMenu(); });
  hls.on(Hls.Events.SUBTITLE_TRACKS_UPDATED, function () { syncHlsSubs(); buildAMenu(); });
  hls.on(Hls.Events.LEVEL_SWITCHED, function () { updateBadge(); });
  hls.on(Hls.Events.ERROR, function (e, d) {
    var info = d.type + ' / ' + d.details + (d.response && d.response.code ? ' / HTTP ' + d.response.code : '') + (d.fatal ? ' (ölümcül)' : '');
    if (d.fatal || /manifest|key|levelLoad/i.test(d.details)) diag('hls hata: ' + info + (d.url ? ' — ' + d.url.slice(0, 160) : ''));
    if (!d.fatal) return;
    if (d.type === Hls.ErrorTypes.NETWORK_ERROR && netRetry < 3 && d.details !== 'manifestLoadError') { netRetry++; setTimeout(function () { hls && hls.startLoad(); }, 1000 * netRetry); return; }
    if (d.type === Hls.ErrorTypes.MEDIA_ERROR && mediaRetry < 2) { mediaRetry++; hls.recoverMediaError(); return; }
    errorBox(d.details + (d.response && d.response.code ? ', HTTP ' + d.response.code : ''));
  });
  hls.loadSource(O.url);
  hls.attachMedia(v);
}

// ================= kalite =================
function levelList() {
  if (!hls || !hls.levels) return [];
  var byH = {};
  hls.levels.forEach(function (l, i) { var h = l.height || 0; if (!byH[h] || l.bitrate > hls.levels[byH[h]].bitrate) byH[h] = i; });
  return Object.keys(byH).map(function (h) { return { h: +h, i: byH[h] }; }).filter(function (x) { return x.h > 0; }).sort(function (a, b) { return b.h - a.h; });
}
function applyQualityPref() {
  var ls = levelList(), pref = O.quality || 'auto';
  if (!ls.length || pref === 'auto') return;
  var pick = pref === 'max' ? ls[0] : (ls.filter(function (x) { return x.h <= parseInt(pref, 10); })[0] || ls[ls.length - 1]);
  hls.currentLevel = pick.i;
}
function buildQMenu() {
  var ls = levelList(), h = '<h5>Kalite</h5>', auto = !hls || hls.autoLevelEnabled;
  if (ls.length > 1) {
    h += '<button data-q="-1" class="' + (auto ? 'on' : '') + '">Otomatik<small>bağlantıya göre</small></button>';
    ls.forEach(function (x) { h += '<button data-q="' + x.i + '" class="' + (!auto && hls.currentLevel === x.i ? 'on' : '') + '">' + x.h + 'p<small>' + qTag(x.h) + '</small></button>'; });
  } else h += '<button class="on" disabled>Tek kalite<small>kaynak böyle sunuyor</small></button>';
  $('menu').innerHTML = h;
  $('menu').querySelectorAll('[data-q]').forEach(function (b) {
    b.onclick = function (e) {
      e.stopPropagation(); var i = +b.dataset.q;
      hls.currentLevel = i; $('menu').classList.remove('on');
      toast(i < 0 ? 'Otomatik kalite' : (hls.levels[i].height + 'p seçildi')); buildQMenu();
    };
  });
  updateBadge();
}
function updateBadge() {
  var h = v.videoHeight || (hls && hls.currentLevel >= 0 && hls.levels[hls.currentLevel] ? hls.levels[hls.currentLevel].height : 0);
  $('qhd').textContent = h ? qTag(h) : '…';
  $('ql').textContent = (hls && !hls.autoLevelEnabled ? 'Sabit' : 'Otomatik') + (h ? ' · ' + qName(h) : '');
}

// ================= ses (dublaj) =================
function audioList() {
  if (!hls) return [];
  return hls.audioTracks.map(function (a, i) { return { i: i, label: nice(a.name, a.lang), lang: langCode(a.lang), name: a.name, def: !!a.default }; });
}
function chooseAudio() {
  var as = audioList(); if (as.length < 2) return;
  var p = stored('audioPref'), pl = stored('audioLang');
  var pick = as.filter(function (a) { return p && a.name === p; })[0] || as.filter(function (a) { return pl && a.lang === pl; })[0];
  if (pick && hls.audioTrack !== pick.i) { hls.audioTrack = pick.i; diag('ses seçildi (tercih): ' + pick.label); }
}
function setAudio(a) {
  if (!hls) return;
  hls.audioTrack = a.i; store('audioPref', a.name || ''); store('audioLang', a.lang || '');
  toast(a.label + ' seçildi'); diag('ses değiştirildi: ' + a.label);
  if (a.lang === 'tr' && subSel && subSel.lang === 'tr') setSub(null, false);
  buildAMenu();
}

// ================= altyazı =================
// kaynaklar: hls (yayının altyazı kanalı), cc (gömülü), ext (sitenin dosyası), local (bilgisayardan)
function addExtSub(s) {
  var t = document.createElement('track');
  t.kind = 'subtitles'; t.label = s.label; t.srclang = s.lang || 'und'; t.src = s.src;
  s.kind = s.kind || 'ext'; s.el = t; s.tt = null;
  t.addEventListener('load', function () { if (subSel === s) toast(s.label + ' altyazı açık'); s.failed = false; buildAMenu(); });
  t.addEventListener('error', function () { s.failed = true; diag('altyazı yüklenemedi: ' + s.label); if (subSel === s) toast('Altyazı yüklenemedi: ' + s.label); buildAMenu(); });
  v.appendChild(t);
  s.tt = t.track; s.tt.mode = 'disabled'; s.tt._ours = true;
  subs.push(s);
  return s;
}
function syncHlsSubs() {
  if (!hls) return;
  subs = subs.filter(function (s) { return s.kind !== 'hls'; });
  hls.subtitleTracks.forEach(function (t, i) {
    subs.unshift({ kind: 'hls', idx: i, label: nice(t.name, t.lang), lang: langCode(t.lang), forced: !!t.forced });
  });
  subs.sort(function (a, b) { return (a.kind === 'hls' ? 0 : 1) - (b.kind === 'hls' ? 0 : 1); });
  if (!subSel || subSel.kind === 'hls') setSub(pickDefaultSub(), false);
}
// yayına gömülü (CEA-608) altyazılar
v.textTracks.addEventListener('addtrack', function (ev) {
  var t = ev.track;
  if (t._ours || t.kind !== 'captions') return;
  if (subs.some(function (s) { return s.tt === t; })) return;
  subs.push({ kind: 'cc', tt: t, label: nice(t.label, t.language) + ' (gömülü)', lang: langCode(t.language) });
  buildAMenu();
});
function pickDefaultSub() {
  var p = stored('subPref');
  if (p === 'off') return null;
  var usable = subs.filter(function (s) { return !s.failed && !s.forced; });
  var by = function (f) { return usable.filter(f)[0] || null; };
  if (p) { var s = by(function (x) { return x.label === p; }) || by(function (x) { return x.lang && x.lang === p; }); if (s) return s; }
  var a = audioList().filter(function (x) { return hls && x.i === hls.audioTrack; })[0];
  if (a && a.lang === 'tr') return null;                // Türkçe dublaj seçiliyse altyazı kapalı başla
  return by(function (x) { return x.lang === 'tr' || /türk|turk/i.test(x.label); }) || (usable.length ? usable[0] : null);
}
function hlsTextTrack(s) {
  // hls.js altyazı kanalını video.textTracks içine ekler: adı ve dili tutan, bizim olmayan izi bul
  var t = hls && hls.subtitleTracks[s.idx], best = null;
  for (var i = 0; i < v.textTracks.length; i++) {
    var tt = v.textTracks[i];
    if (tt._ours || tt.kind === 'metadata') continue;
    if (t && (tt.label === t.name || tt.label === (t.name || t.lang)) && (!t.lang || !tt.language || tt.language === t.lang)) best = tt;
  }
  return best;
}
function setSub(s, remember) {
  subs.forEach(function (x) { if (x.tt && x !== s && (x.kind === 'ext' || x.kind === 'local' || x.kind === 'cc')) x.tt.mode = 'disabled'; });
  subSel = s;
  if (hls) {
    if (s && s.kind === 'hls') { hls.subtitleDisplay = false; hls.subtitleTrack = s.idx; setTimeout(function () { s.tt = hlsTextTrack(s); if (s.tt) s.tt.mode = 'hidden'; }, 300); }
    else hls.subtitleTrack = -1;
  }
  if (s && s.tt && s.kind !== 'hls') { s.tt.mode = 'hidden'; if (s.el && s.el.readyState !== 2) toast('Altyazı yükleniyor…'); }
  if (remember) store('subPref', s ? (s.lang || s.label) : 'off');
  if (s) diag('altyazı seçildi: ' + s.label + ' (' + s.kind + ')');
  lastSubText = null; renderSubs(); buildAMenu();
}
function renderSubs() {
  var box = $('subs'), text = '';
  var s = subSel;
  if (s && s.kind === 'hls' && (!s.tt || s.tt.mode === 'disabled')) { s.tt = hlsTextTrack(s); if (s.tt) s.tt.mode = 'hidden'; }
  if (s && s.tt && s.tt.cues) {
    var t = v.currentTime - subOffset, out = [];
    for (var i = 0; i < s.tt.cues.length; i++) {
      var c = s.tt.cues[i];
      if (c.startTime <= t && c.endTime > t) out.push(String(c.text || '').replace(/<[^>]+>/g, '').replace(/\{\\[^}]*\}/g, '').replace(/\\N/g, '\n'));
    }
    text = out.join('\n');
  }
  if (text === lastSubText) return;
  lastSubText = text; box.innerHTML = '';
  if (text) { var sp = document.createElement('span'); sp.textContent = text; box.appendChild(sp); }
}
setInterval(renderSubs, 100);
function shiftSubs(d) {
  subOffset = Math.round((subOffset + d) * 10) / 10; lastSubText = null; renderSubs(); buildAMenu();
  toast('Altyazı zamanlaması: ' + (subOffset > 0 ? '+' : '') + subOffset.toFixed(1) + ' sn');
}
function srtToVtt(t) {
  t = t.replace(/\r\n?/g, '\n').replace(/^﻿/, '');
  if (/^\s*WEBVTT/.test(t)) return t;
  return 'WEBVTT\n\n' + t.replace(/(\d{1,2}:\d{2}:\d{2}),(\d{1,3})/g, '$1.$2');
}
$('subfile').addEventListener('change', function () {
  var f = this.files[0]; if (!f) return;
  f.arrayBuffer().then(function (buf) {
    var text; try { text = new TextDecoder('utf-8', { fatal: true }).decode(buf); } catch (e) { text = new TextDecoder('windows-1254').decode(buf); }
    var s = addExtSub({ kind: 'local', label: f.name.replace(/\.(srt|vtt)$/i, ''), lang: '', src: URL.createObjectURL(new Blob([srtToVtt(text)], { type: 'text/vtt' })) });
    setSub(s, false);
  });
  this.value = '';
});

function buildAMenu() {
  if (!O) return;
  var as = audioList(), cur = hls ? hls.audioTrack : -1;
  var h = '<div class="cols"><div><h5>Ses</h5>';
  if (as.length > 1) as.forEach(function (a) { h += '<button data-a="' + a.i + '" class="' + (a.i === cur ? 'on' : '') + '">' + esc(a.label) + (a.def ? '<small>varsayılan</small>' : '') + '</button>'; });
  else h += '<div class="none">' + (as.length ? esc(as[0].label) : 'Videonun kendi sesi') + '<br>Bu yayında başka ses kanalı yok. Site dublajı ayrı video olarak veriyorsa sitede "Dublaj"ı seçip oynatın, sonra İzle\'ye basın.</div>';
  h += '</div><div><h5>Altyazı</h5><button data-s="-1" class="' + (!subSel ? 'on' : '') + '">Kapalı</button>';
  subs.forEach(function (s, i) {
    var tag = s.failed ? 'yüklenemedi' : s.kind === 'local' ? 'bilgisayardan' : s.kind === 'hls' ? 'yayından' : s.kind === 'cc' ? '' : 'siteden';
    h += '<button data-s="' + i + '" class="' + (s === subSel ? 'on' : '') + '">' + esc(s.label) + (tag ? '<small>' + tag + '</small>' : '') + '</button>';
  });
  if (!subs.length) h += '<div class="none">Altyazı bulunamadı. Sitenin oynatıcısında altyazıyı açıp birkaç saniye oynatın, sonra İzle\'ye yeniden basın; ya da dosyadan yükleyin.</div>';
  h += '</div></div><div class="foot"><div class="off"><span>Zamanlama</span><button data-o="-0.5">−</button><b>' + (subOffset > 0 ? '+' : '') + subOffset.toFixed(1) + ' sn</b><button data-o="0.5">+</button></div>' +
       '<button class="load" data-f="1">Bilgisayardan altyazı yükle…</button></div>';
  var m = $('amenu'); m.innerHTML = h;
  m.querySelectorAll('[data-a]').forEach(function (b) { b.onclick = function (e) { e.stopPropagation(); setAudio(as.filter(function (a) { return a.i === +b.dataset.a; })[0]); }; });
  m.querySelectorAll('[data-s]').forEach(function (b) { b.onclick = function (e) { e.stopPropagation(); var i = +b.dataset.s; setSub(i < 0 ? null : subs[i], true); }; });
  m.querySelectorAll('[data-o]').forEach(function (b) { b.onclick = function (e) { e.stopPropagation(); shiftSubs(parseFloat(b.dataset.o)); }; });
  m.querySelector('[data-f]').onclick = function (e) { e.stopPropagation(); $('subfile').click(); };
  var parts = [], ca = as.filter(function (a) { return a.i === cur; })[0];
  if (as.length > 1 && ca) parts.push(ca.label);
  parts.push(subSel ? subSel.label : (subs.length ? 'Altyazı kapalı' : 'Altyazı yok'));
  $('al').textContent = parts.join(' · ');
}
$('ab').onclick = function (e) { e.stopPropagation(); $('menu').classList.remove('on'); $('amenu').classList.toggle('on'); };
$('amenu').addEventListener('click', function (e) { e.stopPropagation(); });
$('qb').onclick = function (e) { e.stopPropagation(); $('amenu').classList.remove('on'); $('menu').classList.toggle('on'); };
document.addEventListener('click', function () { $('menu').classList.remove('on'); $('amenu').classList.remove('on'); });
function hideUi(on) { document.body.classList.toggle('noui', !!on); }
// favori (kalp): uygulama durumu bildirir
function setFav(on, silent) {
  var p = $('fbp'); p.setAttribute('fill', on ? '#ff5c6e' : 'none'); p.setAttribute('stroke', on ? '#ff5c6e' : 'currentColor');
  $('fl').textContent = on ? 'Favorilerde' : 'Favori'; $('fb').title = on ? 'Favorilerden çıkar (L)' : 'Favorilere ekle (L)';
  if (!silent) toast(on ? 'Favorilere eklendi' : 'Favorilerden çıkarıldı');
}
$('fb').onclick = function (e) { e.stopPropagation(); send({ cmd: 'fav' }); };

// ================= olaylar ve ilerleme =================
v.addEventListener('waiting', function () { $('spin').style.display = 'block'; });
v.addEventListener('playing', function () { $('spin').style.display = 'none'; msg(''); netRetry = 0; });
v.addEventListener('canplay', function () { $('spin').style.display = 'none'; });
v.addEventListener('resize', function () { updateBadge(); if (v.videoHeight) send({ cmd: 'quality', label: qName(v.videoHeight) }); });
function report(force) {
  if (!O || !isFinite(v.duration)) return;
  if (!force && Date.now() - lastSent < 5000) return;
  lastSent = Date.now();
  send({ cmd: 'progress', pos: v.currentTime, dur: v.duration, h: v.videoHeight, playing: !v.paused });
}
v.addEventListener('timeupdate', function () { report(false); });
v.addEventListener('pause', function () { report(true); });
v.addEventListener('ended', function () { report(true); });
v.addEventListener('volumechange', function () { store('vol', v.volume); store('muted', v.muted ? '1' : '0'); });
v.addEventListener('error', function () {
  if (hls) return;   // hls.js kendi hatalarını bildirir
  diag('tarayıcı oynatıcısı hata: ' + (v.error ? v.error.code + ' ' + v.error.message : '?'));
  errorBox(v.error ? v.error.message : '');
});
window.addEventListener('beforeunload', function () { report(true); });

function poke() {
  document.body.classList.remove('idle'); clearTimeout(idleT);
  idleT = setTimeout(function () {
    if (!v.paused && !$('menu').classList.contains('on') && !$('amenu').classList.contains('on') && !$('spdmenu').classList.contains('on')) document.body.classList.add('idle');
  }, 2600);
}
document.addEventListener('mousemove', poke);
v.addEventListener('pause', poke);

// ================= hız ve jenerik atlama =================
var SPEEDS = [0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];
function speedLabel(x) { return (x === 1 ? '1' : String(x).replace('.', ',')) + '×'; }
function setSpeed(x) {
  x = Math.min(2, Math.max(0.5, x));
  v.defaultPlaybackRate = x; v.playbackRate = x;
  $('bspd').textContent = speedLabel(x);
  $('bspd').style.background = x === 1 ? '' : '#ffffff26';
  buildSpeedMenu(); toast('Hız: ' + speedLabel(x));
}
function stepSpeed(d) {
  var i = SPEEDS.indexOf(v.playbackRate); if (i < 0) i = 2;
  setSpeed(SPEEDS[Math.min(SPEEDS.length - 1, Math.max(0, i + d))]);
}
function buildSpeedMenu() {
  var h = '<h5>Oynatma hızı</h5>';
  SPEEDS.slice().reverse().forEach(function (x) { h += '<button data-sp="' + x + '" class="' + (x === v.playbackRate ? 'on' : '') + '">' + speedLabel(x) + (x === 1 ? ' · normal' : '') + '</button>'; });
  $('spdmenu').innerHTML = h;
  $('spdmenu').querySelectorAll('[data-sp]').forEach(function (b) { b.onclick = function (e) { e.stopPropagation(); setSpeed(parseFloat(b.dataset.sp)); $('spdmenu').classList.remove('on'); }; });
}
// kaynak değişince (kalite / dublaj) tarayıcı hızı sıfırlar: seçili hızı koru
v.addEventListener('loadedmetadata', function () { var x = v.defaultPlaybackRate || 1; if (v.playbackRate !== x) v.playbackRate = x; });
$('bspd').onclick = function (e) { e.stopPropagation(); $('menu').classList.remove('on'); $('amenu').classList.remove('on'); buildSpeedMenu(); $('spdmenu').classList.toggle('on'); };
$('spdmenu').addEventListener('click', function (e) { e.stopPropagation(); });
function skipIntro() { if (isLive()) return; v.currentTime = Math.min(v.duration - 1, v.currentTime + 85); toast('Jenerik atlandı · ' + fmt(v.currentTime)); }
$('bskip').onclick = function (e) { e.stopPropagation(); skipIntro(); };
document.addEventListener('click', function () { $('spdmenu').classList.remove('on'); });

// ================= kontrol çubuğu =================
var ICON = {
  play: '<svg viewBox="0 0 24 24"><path fill="currentColor" d="M7 4.5v15a1 1 0 0 0 1.5.86l12.5-7.5a1 1 0 0 0 0-1.72L8.5 3.64A1 1 0 0 0 7 4.5z"/></svg>',
  pause: '<svg viewBox="0 0 24 24"><rect x="6" y="4" width="4.2" height="16" rx="1.2" fill="currentColor"/><rect x="13.8" y="4" width="4.2" height="16" rx="1.2" fill="currentColor"/></svg>',
  vol: '<svg viewBox="0 0 24 24"><path fill="currentColor" d="M4 9h4l5-4v14l-5-4H4z"/><path fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" d="M16 9a4 4 0 0 1 0 6M18.5 6.5a7.5 7.5 0 0 1 0 11"/></svg>',
  mute: '<svg viewBox="0 0 24 24"><path fill="currentColor" d="M4 9h4l5-4v14l-5-4H4z"/><path stroke="currentColor" stroke-width="2" stroke-linecap="round" d="m16 9.5 5 5m0-5-5 5"/></svg>',
  fs: '<svg viewBox="0 0 24 24"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" d="M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"/></svg>',
  unfs: '<svg viewBox="0 0 24 24"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" d="M9 4v5H4M20 9h-5V4M15 20v-5h5M4 15h5v5"/></svg>'
};
function isLive() { return !isFinite(v.duration); }
function syncButtons() {
  $('bp').innerHTML = v.paused ? ICON.play : ICON.pause;
  $('bm').innerHTML = v.muted || v.volume === 0 ? ICON.mute : ICON.vol;
  $('vr').value = v.muted ? 0 : v.volume;
  $('bfs').innerHTML = document.fullscreenElement ? ICON.unfs : ICON.fs;
  $('bfs').title = document.fullscreenElement ? 'Tam ekrandan çık (F / Esc)' : 'Tam ekran (F)';
}
function syncTime() {
  var live = isLive() && v.readyState > 0;
  $('seek').style.visibility = live ? 'hidden' : 'visible';
  $('bskip').style.display = live ? 'none' : '';
  $('live').style.display = live ? 'inline-block' : 'none';
  $('time').textContent = live ? fmt(v.currentTime) : fmt(v.currentTime) + ' / ' + fmt(v.duration || 0);
  if (live || !v.duration) return;
  var p = v.currentTime / v.duration * 100;
  $('played').style.width = p + '%'; $('knob').style.left = p + '%';
  var b = 0;
  for (var i = 0; i < v.buffered.length; i++) if (v.buffered.start(i) <= v.currentTime + 0.5) b = Math.max(b, v.buffered.end(i));
  $('buf').style.width = Math.min(100, b / v.duration * 100) + '%';
}
['play', 'pause', 'volumechange'].forEach(function (ev) { v.addEventListener(ev, syncButtons); });
['timeupdate', 'durationchange', 'progress', 'loadedmetadata', 'seeked'].forEach(function (ev) { v.addEventListener(ev, syncTime); });
document.addEventListener('fullscreenchange', syncButtons);
function togglePlay() { if (v.paused) v.play(); else v.pause(); }
$('bp').onclick = function (e) { e.stopPropagation(); togglePlay(); };
$('bb').onclick = function (e) { e.stopPropagation(); v.currentTime -= 10; };
$('bf').onclick = function (e) { e.stopPropagation(); v.currentTime += 10; };
$('bm').onclick = function (e) { e.stopPropagation(); v.muted = !v.muted; if (!v.muted && v.volume === 0) v.volume = 0.5; };
$('vr').oninput = function () { v.volume = +this.value; v.muted = +this.value === 0; };
$('bfs').onclick = function (e) { e.stopPropagation(); fullscreen(); };
$('bar').addEventListener('click', function (e) { e.stopPropagation(); });
function seekRatio(e) { var r = $('seek').getBoundingClientRect(); return Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)); }
$('seek').addEventListener('mousemove', function (e) {
  if (!v.duration || isLive()) return;
  var x = seekRatio(e); $('tip').style.left = (x * 100) + '%'; $('tip').textContent = fmt(x * v.duration);
});
$('seek').addEventListener('mousedown', function (e) {
  if (!v.duration || isLive()) return;
  e.preventDefault(); $('seek').classList.add('drag');
  var move = function (ev) { var x = seekRatio(ev); $('played').style.width = x * 100 + '%'; $('knob').style.left = x * 100 + '%'; $('tip').style.left = x * 100 + '%'; $('tip').textContent = fmt(x * v.duration); };
  var up = function (ev) {
    document.removeEventListener('mousemove', move); document.removeEventListener('mouseup', up);
    $('seek').classList.remove('drag'); v.currentTime = seekRatio(ev) * v.duration;
  };
  move(e); document.addEventListener('mousemove', move); document.addEventListener('mouseup', up);
});
var clickT = 0;
v.addEventListener('click', function () {
  if ($('menu').classList.contains('on') || $('amenu').classList.contains('on')) return;
  clearTimeout(clickT); clickT = setTimeout(togglePlay, 220);
});
v.addEventListener('dblclick', function (e) { e.preventDefault(); clearTimeout(clickT); fullscreen(); });
// Tek tam ekran modu: her zaman sayfanın tamamı (başlık, menüler ve kontroller görünür kalır)
function fullscreen() { if (document.fullscreenElement) document.exitFullscreen(); else document.documentElement.requestFullscreen().catch(function () {}); }
document.addEventListener('keydown', function (e) {
  var k = e.key, done = true;
  if (k === ' ' || k === 'k' || k === 'K') togglePlay();
  else if (k === 'f' || k === 'F' || k === 'Enter') fullscreen();
  else if (k === 'ArrowRight') { v.currentTime += e.shiftKey ? 60 : 10; toast('+' + (e.shiftKey ? 60 : 10) + ' sn  ·  ' + fmt(v.currentTime)); }
  else if (k === 'ArrowLeft') { v.currentTime -= e.shiftKey ? 60 : 10; toast('−' + (e.shiftKey ? 60 : 10) + ' sn  ·  ' + fmt(v.currentTime)); }
  else if (k === 'ArrowUp') { v.volume = Math.min(1, v.volume + 0.05); v.muted = false; toast('Ses %' + Math.round(v.volume * 100)); }
  else if (k === 'ArrowDown') { v.volume = Math.max(0, v.volume - 0.05); toast('Ses %' + Math.round(v.volume * 100)); }
  else if (k === 'm' || k === 'M') { v.muted = !v.muted; toast(v.muted ? 'Ses kapalı' : 'Ses açık'); }
  else if (k === 'c' || k === 'C') { var nx = subSel ? null : (pickDefaultSub() || subs[0] || null); setSub(nx, true); toast(nx ? nx.label + ' altyazı' : 'Altyazı kapalı'); }
  else if (k === 'a' || k === 'A') { var as = audioList(); if (as.length > 1) setAudio(as[(hls.audioTrack + 1) % as.length]); }
  else if ((k === 'l' || k === 'L') && O && O.canFav) send({ cmd: 'fav' });
  else if (k === '>' || (k === '.' && e.shiftKey)) stepSpeed(1);
  else if (k === '<' || (k === ',' && e.shiftKey)) stepSpeed(-1);
  else if (k === 's' || k === 'S') skipIntro();
  else if (k === 'g' || k === 'G') shiftSubs(-0.5);
  else if (k === 'h' || k === 'H') shiftSubs(0.5);
  else if (k === 'Escape' && document.fullscreenElement) document.exitFullscreen();
  else done = false;
  if (done) { e.preventDefault(); e.stopPropagation(); poke(); }
}, true);
syncButtons(); syncTime(); poke();
