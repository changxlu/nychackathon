// Dextra web app: practice home, course catalog, attempt score and replay.
// No build step and no dependencies, so it runs offline from `python -m edu.app`.
// This file never computes a score. Numbers, verdicts and feedback sentences
// all come from the server, which runs edu.scorer on the raw session file.

const view = document.querySelector('#view');
const TOOL_NAMES = { grasper_L: 'Left grasper', grasper_R: 'Right grasper', scissors: 'Scissors', clip_applier: 'Clip applier', hook: 'Hook' };
const TOOL_COLORS = { grasper_L: '#eba24e', grasper_R: '#74b8e6', scissors: '#c6a8f0', clip_applier: '#8fd3b6', hook: '#f0d36a' };
let stopReplay = () => {};

// ---------- small helpers ----------

function el(tag, attrs = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (value === null || value === undefined || value === false) continue;
    if (key === 'class') node.className = value;
    else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else if (key === 'text') node.textContent = value;
    else node.setAttribute(key, value === true ? '' : value);
  }
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    node.append(child.nodeType ? child : document.createTextNode(String(child)));
  }
  return node;
}

// Replace the page content. Accepts nodes, strings, nested arrays and nulls.
function show(...content) {
  view.replaceChildren(...content.flat(Infinity).filter((item) => item !== null && item !== undefined && item !== false));
}

async function getJSON(url) {
  let response;
  try {
    response = await fetch(url);
  } catch {
    throw new Error('The app server is not answering. Start it with "python -m edu.app" and reload.');
  }
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.error || `The server answered ${response.status}.`);
  return body;
}

const words = (id) => String(id ?? '').replaceAll('_', ' ');
const seconds = (t) => `${Number(t).toFixed(2)} s`;
const modeName = (mode) => (mode === 'assessed' ? 'Assessed' : mode === 'practice' ? 'Practice' : '—');

function verdict(passed, cls = 'verdict') {
  if (passed === true) return el('span', { class: `${cls} pass` }, 'Passed');
  if (passed === false) return el('span', { class: `${cls} fail` }, 'Not passed');
  return el('span', { class: `${cls} none` }, 'No verdict');
}

function problem(title, message) {
  return el('div', { class: 'problem', role: 'alert' }, el('h2', { style: 'margin-top:0' }, title), el('p', {}, message));
}

// Plain-language versions of the scorer's flags.
function flagText(flag) {
  const [code, arg] = flag.split(/:(.*)/s);
  const table = {
    over_max: `Over the limit for ${words(arg).replace(/ (s|m)$/, '')}.`,
    unsourced_target: `The target for ${words(arg)} names no published source, so it is shown without a pass line.`,
    no_sourced_targets: 'This task has no published targets yet, so there is no pass or fail.',
    missing_step: `Step not completed: ${words(arg)}.`,
    no_task_start: 'The recording has no start marker.',
    no_task_end: 'The recording stops before the task ended, so the attempt is incomplete.',
    truncated_last_line: 'The last line of the recording was cut off, as after a crash. The rest was scored.',
    time_out_of_order: 'Some lines in the recording are out of time order.',
    pose_missing_fields: 'Some tool samples are missing fields the telemetry contract lists.',
    events_outside_task_window: 'Some events fall before the start or after the end of the task. They are not counted.',
    hints_uncounted_no_overlay_log: 'There is no record of the cards shown during this attempt, so hint cards are not in the assist count.',
    quiz_unscored_no_overlay_log: 'Quiz answers were recorded, but without the record of the cards shown they cannot be marked.',
    overlay_log_names_no_session: 'The record of cards shown does not say which attempt it belongs to.',
    overlay_answer_unknown_id: `An answer was recorded for card ${arg}, which is not in the record of cards shown.`,
    hint_or_quiz_in_assessed_mode: 'A hint or quiz card appeared during an assessed attempt, which the rules do not allow.',
    history_skipped: `An earlier recording, ${arg}, could not be read and was left out of the simulated level.`,
    duplicate_task_start: 'The recording has more than one start marker. The first was used.',
    duplicate_task_end: 'The recording has more than one end marker. The first was used.',
  };
  return table[code] ?? flag;
}

// ---------- pages ----------

// "48 s target, limit of 300 s", read from the task file by the server.
function limitsText(task) {
  return (task.limits ?? []).map((limit) => {
    const parts = [];
    if (limit.target !== null) parts.push(`${limit.target}${limit.unit} target`);
    if (limit.max !== null) parts.push(`limit of ${limit.max}${limit.unit}`);
    return `${limit.label}: ${parts.join(', ')}`;
  }).join('. ');
}

async function postJSON(url, payload) {
  const response = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) });
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.error || `The server answered ${response.status}.`);
  return body;
}

// Box-trainer tasks have no anatomy and use case_000 (contracts/telemetry.schema.json).
const defaultCase = (task) => task.case_id || (task.task_id.startsWith('fls_') ? 'case_000' : 'case_001');
let stopLive = () => {};

// Shown only when the app runs with --live. Sends Contract 4 task_launch and opens the score page on task_end.
function launchPanel(task, live) {
  const status = el('p', { class: 'small quiet', role: 'status' });
  const mode = el('select', { 'aria-label': 'Mode' }, el('option', { value: 'practice' }, 'Practice'), el('option', { value: 'assessed' }, 'Assessed'));
  const user = el('input', { type: 'text', value: localStorage.getItem('user_id') || 'u_01', size: 10, 'aria-label': 'Learner ID' });
  const button = el('button', { type: 'button' }, 'Start in the simulator');
  // Only cases that hold the structures the task uses (from each case's manifest).
  const cases = task.cases || [];
  const pick = cases.length ? el('select', { 'aria-label': 'Case' }, cases.map((c) =>
    el('option', { value: c.case_id }, `${c.case_id} (${c.modality || 'scan'}${c.low_confidence ? ', low confidence' : ''})`))) : null;
  button.onclick = async () => {
    button.disabled = true;
    try {
      localStorage.setItem('user_id', user.value);
      await postJSON('/api/launch', { task_id: task.task_id, case_id: pick ? pick.value : defaultCase(task), mode: mode.value, user_id: user.value });
      status.textContent = 'Sent to the simulator. This page opens the score when the task ends.';
      launchedHere = true;
    } catch (error) {
      status.textContent = error.message;
    }
    button.disabled = false;
  };
  status.textContent = live.connected ? 'Simulator connected.' : 'Simulator not connected. Recorded attempts still work.';
  return el('div', { class: 'launch' }, el('label', {}, 'Learner ', user), ' ', mode, ' ', pick, pick ? ' ' : null, button, status);
}

// The attending panel: typed questions, and push-to-talk driven by the simulator's
// talk_start / talk_end (Contract 4). The microphone and speech live here, never in Unity.
const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
let launchedHere = false;

function attendingPanel() {
  const status = el('p', { class: 'small quiet', role: 'status' });
  const caption = el('p', { class: 'caption', 'aria-live': 'polite' });
  const input = el('input', { type: 'text', size: 40, maxlength: 500, 'aria-label': 'Question for the attending', placeholder: 'Type a question for the attending' });
  const send = el('button', { type: 'submit' }, 'Ask');
  const mic = el('button', { type: 'button' }, 'Allow microphone');

  const say = (text) => {
    caption.textContent = text;
    if (!window.speechSynthesis) return;
    speechSynthesis.cancel();
    speechSynthesis.speak(new SpeechSynthesisUtterance(text));
  };
  // The task never waits for this: the answer arrives whenever it arrives.
  const ask = async (question, spoken) => {
    if (!question.trim()) return;
    caption.textContent = 'Thinking…';
    try {
      const reply = await postJSON('/api/ask', { question, spoken });
      if (reply.text.length) say(reply.text.join(' '));
      else caption.textContent = 'No answer was sent. Start a task first.';
    } catch (error) {
      caption.textContent = error.message;
    }
  };
  const form = el('form', {}, input, ' ', send);
  form.onsubmit = (event) => { event.preventDefault(); ask(input.value, false); input.value = ''; };

  let hearing = null;
  const listen = () => {
    if (!Recognition || hearing) return;
    const heard = [];
    const rec = new Recognition();
    rec.lang = 'en-US'; rec.continuous = true; rec.interimResults = true;
    rec.onresult = (event) => {
      let interim = '';
      for (let i = event.resultIndex; i < event.results.length; i += 1) {
        if (event.results[i].isFinal) heard.push(event.results[i][0].transcript); else interim += event.results[i][0].transcript;
      }
      caption.textContent = `Heard: ${heard.join(' ')} ${interim}`;
      hearing.interim = interim;
    };
    rec.onerror = (event) => { status.textContent = `Voice is not available (${event.error}). Type the question instead.`; };
    hearing = { rec, heard, interim: '', done: new Promise((resolve) => { rec.onend = resolve; }) };
    try { rec.start(); caption.textContent = 'Listening…'; } catch (error) { hearing = null; }
  };
  const finish = async () => {
    if (!hearing) return;
    const mine = hearing;
    mine.rec.stop();
    await Promise.race([mine.done, new Promise((resolve) => setTimeout(resolve, 1500))]);
    hearing = null;
    const question = (mine.heard.join(' ') || mine.interim).trim();
    if (question) ask(question, true);
    else caption.textContent = 'Nothing was heard. Hold the talk button while you speak, or type the question.';
  };

  if (!Recognition) {
    status.textContent = 'This browser cannot turn speech into text. Typed questions work. For voice, use Chrome or Edge.';
    mic.hidden = true;
  } else {
    status.textContent = 'Voice: hold the talk button in the simulator, speak, then let go. The answer is spoken and shown here and in the headset.';
    mic.onclick = async () => {
      try {
        const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
        stream.getTracks().forEach((track) => track.stop());
        mic.hidden = true;
      } catch (error) {
        status.textContent = 'The microphone is blocked. Typed questions still work.';
      }
    };
  }

  let talking = false;
  stopLive();
  const timer = setInterval(async () => {
    const live = await getJSON('/api/live').catch(() => null);
    if (!live) return;
    if (live.talking && !talking) listen();
    if (!live.talking && talking) finish();
    talking = live.talking;
    if (launchedHere && live.phase === 'finished' && live.session_id) {
      launchedHere = false;
      stopLive();
      location.hash = `#/attempt/${live.session_id}`;
    }
  }, 300);
  stopLive = () => { clearInterval(timer); if (hearing) hearing.rec.abort(); stopLive = () => {}; };

  return el('section', { class: 'attending', 'aria-label': 'Attending' },
    el('h2', {}, 'Ask the attending'), form, mic, caption, status,
    el('p', { class: 'small quiet' }, 'In practice, each answer that helps is counted as an assist next to the score. In an assessed attempt the attending answers only about controls and safety.'));
}

async function homePage() {
  const [catalog, { attempts }, live] = await Promise.all([getJSON('/api/catalog'), getJSON('/api/attempts'),
    getJSON('/api/live').catch(() => ({ enabled: false }))]);
  const ready = catalog.tracks.flatMap((track) => track.tasks).filter((task) => task.status === 'available');
  const rows = attempts.map((a) => {
    const open = () => { location.hash = `#/attempt/${a.session_id}`; };
    if (a.error) {
      return el('tr', {},
        el('td', {}, el('a', { href: `#/attempt/${a.session_id}` }, a.session_id)),
        el('td', { colspan: 5 }, el('span', { class: 'verdict none' }, 'Could not be scored'), el('div', { class: 'small quiet' }, a.error)));
    }
    return el('tr', { class: 'link', onclick: open },
      el('td', {}, el('a', { href: `#/attempt/${a.session_id}` }, a.task_title), el('div', { class: 'small quiet' }, a.session_id)),
      el('td', {}, modeName(a.mode)),
      el('td', { class: 'hide-narrow' }, a.user_id ? el('a', { href: `#/learner/${a.user_id}`, onclick: (event) => event.stopPropagation() }, a.user_id) : '—'),
      el('td', { class: 'num' }, a.metrics.time_s === undefined ? '—' : `${a.metrics.time_s} s`),
      el('td', { class: 'num hide-narrow' }, a.assists),
      el('td', {}, verdict(a.passed)));
  });

  show(
    el('h1', {}, 'Practice'),
    el('p', { class: 'lede' }, 'Rehearse a task in the simulator, then read exactly how the attempt was scored.'),
    el('h2', {}, 'Ready now'),
    ready.length
      ? ready.map((task) => el('div', { class: 'ready' },
          el('h3', {}, task.title),
          el('p', {}, `Start ${task.title} in the simulator. When the task ends, the recording is scored and the attempt appears in the list below.`),
          limitsText(task) ? el('p', { class: 'small quiet' }, `${limitsText(task)}. Each comes from a published source, shown on the score page.`)
            : el('p', { class: 'small quiet' }, 'No published numeric limit yet: the score page shows the measures and the safety rules, with no pass line.'),
          live.enabled ? launchPanel(task, live) : null))
      : el('p', {}, 'No task is ready to practice yet.'),
    live.enabled ? attendingPanel() : null,
    el('h2', {}, attempts.length ? `Attempts (${attempts.length})` : 'Attempts'),
    attempts.length
      ? el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' },
          el('thead', {}, el('tr', {},
            el('th', {}, 'Task'), el('th', {}, 'Mode'), el('th', { class: 'hide-narrow' }, 'Learner'),
            el('th', { class: 'num' }, 'Time'), el('th', { class: 'num hide-narrow' }, 'Assists'), el('th', {}, 'Result'))),
          el('tbody', {}, rows)))
      : el('p', {}, 'No recorded attempts yet. Finish a task in the simulator and reload this page.'));
}

async function coursesPage() {
  const [catalog, { attempts }] = await Promise.all([getJSON('/api/catalog'), getJSON('/api/attempts')]);
  const count = (taskId) => attempts.filter((a) => a.task_id === taskId).length;
  const readyCount = catalog.tracks.flatMap((track) => track.tasks).filter((task) => task.status === 'available').length;
  show(
    el('h1', {}, 'Courses'),
    el('p', { class: 'lede' }, `${readyCount === 1 ? '1 task is' : `${readyCount} tasks are`} ready to practice. The rest are listed so you can see what is being built.`),
    catalog.tracks.map((track) => el('section', { class: 'track' },
      el('h2', {}, track.title),
      el('p', {}, track.about),
      el('ul', { class: 'tasks' }, track.tasks.map((task) => {
        const ready = task.status === 'available';
        const n = task.task_id ? count(task.task_id) : 0;
        return el('li', { class: ready ? '' : 'soon' },
          el('h3', {}, task.title),
          el('span', { class: `status ${ready ? 'available' : 'soon'}` }, ready ? 'Available' : 'Coming soon'),
          el('p', {}, task.about, ready ? [' ', el('a', { href: '#/' }, n === 1 ? 'See 1 attempt' : `See ${n} attempts`), '.'] : null));
      })))));
}

async function attemptPage(sessionId) {
  const a = await getJSON(`/api/attempts/${encodeURIComponent(sessionId)}`);
  const crumb = el('p', { class: 'crumb' }, el('a', { href: '#/' }, 'All attempts'));
  // Anatomy from a scan always carries the training-only line; MRI adds the low-confidence one.
  const caseNotice = a.case ? el('p', { class: 'notice' },
    el('strong', {}, 'Not for clinical use.'), ` Anatomy for ${a.case.case_id} comes from a de-identified ${a.case.modality || ''} scan (${a.case.source || 'source not recorded'}).`,
    a.case.low_confidence ? el('strong', {}, ' Low confidence: this case comes from an MRI scan, where organ outlines are less reliable than from CT.') : null) : null;
  if (a.error) {
    show(crumb, caseNotice, el('h1', {}, sessionId),
      problem('This recording could not be scored', a.error),
      el('p', { class: 'small', style: 'margin-top:1rem' }, el('a', { href: `/api/attempts/${sessionId}/raw` }, 'Download the recorded session')));
    return;
  }
  const { score } = a;

  const facts = el('dl', { class: 'facts' },
    el('div', {}, el('dt', {}, 'Mode'), el('dd', {}, modeName(a.mode))),
    el('div', {}, el('dt', {}, 'Learner'), el('dd', {}, a.user_id)),
    el('div', {}, el('dt', {}, 'Recording'), el('dd', {}, a.session_id)));

  // Coaching arrives after the page: a slow or missing model never delays the score.
  const coach = el('section', { 'aria-label': 'Coaching', class: 'coaching' });
  getJSON(`/api/attempts/${encodeURIComponent(a.session_id)}/coaching`).then((c) => {
    if (!c.lines.length) return;
    coach.replaceChildren(
      el('h2', {}, 'Coaching'),
      ...c.lines.map((line) => el('p', {}, line)),
      el('p', { class: 'small quiet' }, c.source === 'model'
        ? 'Written by an AI model from the result above. It does not set any number or the result.'
        : 'Standard tips for what was missed on this attempt.'));
  }).catch(() => {});

  const summary = el('section', { 'aria-label': 'Result' },
    el('p', { class: `result ${score.pass === true ? 'pass' : score.pass === false ? 'fail' : 'none'}` },
      score.pass === true ? 'Passed' : score.pass === false ? 'Not passed' : 'No verdict'),
    el('ul', { class: 'feedback' }, score.feedback.map((line) => el('li', {}, line))),
    coach,
    el('p', { class: 'downloads' },
      el('a', { href: `/api/attempts/${a.session_id}/score` }, 'Download the score'),
      el('a', { href: `/api/attempts/${a.session_id}/raw` }, 'Download the recorded session')));

  const stage = replayStage(a);

  const metricRows = a.rows.flatMap((row) => {
    const cell = (kind) => {
      if (row[kind] === null) return el('td', { class: 'num quiet' }, '—');
      const met = row[`${kind}_met`];
      return el('td', { class: `num ${met ? 'met' : 'missed'}` }, `${row[kind]}${row.unit}`, el('div', { class: 'small' }, met ? 'met' : 'not met'));
    };
    const main = el('tr', { class: 'has-source' },
      el('th', { scope: 'row' }, row.label),
      el('td', { class: 'num value' }, `${row.display}${row.unit}`),
      cell('target'), cell('max'));
    const source = el('tr', { class: 'source' }, el('td', { colspan: 4 },
      row.source
        ? el('details', {}, el('summary', {}, 'Where these numbers come from'), el('p', {}, row.source))
        : 'No published target for this task, so it is shown without a pass line.'));
    return [main, source];
  });

  // Described, never judged: no published target exists for smoothness on these tasks.
  const reasons = { too_few_samples: 'too little movement recorded', uneven_sample_rate: 'recording rate was not steady', tool_did_not_move: 'tool did not move' };
  const smooth = Object.entries((a.motion && a.motion.smoothness) || {});
  const motionBlock = smooth.length ? [
    el('h2', {}, 'How smooth the movement was'),
    el('p', { class: 'small' }, 'Spectral arc length of each tool\u2019s speed over the whole attempt. Values are negative; closer to zero is smoother. No published target exists for this task, so there is no pass line and it does not count toward the result.'),
    el('div', { class: 'table-wrap' }, el('table', { class: 'metrics' },
      el('thead', {}, el('tr', {}, el('th', {}, 'Tool'), el('th', { class: 'num' }, 'Smoothness (SPARC)'))),
      el('tbody', {}, smooth.map(([tool, m]) => el('tr', {}, el('th', { scope: 'row' }, tool),
        m.sparc === null ? el('td', { class: 'num quiet' }, `Not measured: ${reasons[m.not_measured] || m.not_measured}`) : el('td', { class: 'num value' }, m.sparc.toFixed(2))))))),
    el('details', { class: 'small' }, el('summary', {}, 'Where this measure comes from'), el('p', {}, a.motion.source)),
  ] : [];

  const quiz = score.quiz.asked
    ? (score.quiz.correct === null ? `${score.quiz.asked} answered, not marked` : `${score.quiz.correct} of ${score.quiz.asked} correct`)
    : 'No quiz cards';
  const assistNote = a.mode === 'assessed'
    ? 'Hints and quiz cards are switched off in assessed attempts.'
    : 'Each hint card and each question asked aloud counts as one assist.';

  show(
    crumb,
    caseNotice,
    el('h1', {}, a.task_title),
    facts,
    a.note ? el('p', { class: 'note' }, a.note) : null,
    el('div', { class: 'layout' }, stage.node, summary),
    el('h2', {}, 'What happened, and when'),
    stage.eventList,
    el('h2', {}, 'How it was scored'),
    el('div', { class: 'table-wrap' }, el('table', { class: 'metrics' },
      el('thead', {}, el('tr', {}, el('th', {}, 'Measure'), el('th', { class: 'num' }, 'This attempt'), el('th', { class: 'num' }, 'Target'), el('th', { class: 'num' }, 'Limit'))),
      el('tbody', {}, metricRows))),
    ...motionBlock,
    el('h2', {}, 'Help used'),
    el('p', {}, `Assists: ${score.assists}. Quiz: ${quiz}. `, el('span', { class: 'quiet' }, assistNote)),
    score.flags.length ? [el('h2', {}, 'Notes on this recording'), el('ul', { class: 'notes' }, score.flags.map((f) => el('li', {}, flagText(f))))] : null);
  stage.start();
}

// ---------- replay ----------

function eventInfo(event, attempt) {
  const [name, arg] = event.event.split(/:(.*)/s);
  const tool = event.tool ? ` (${(TOOL_NAMES[event.tool] ?? event.tool).toLowerCase()})` : '';
  switch (name) {
    case 'task_start': return { title: 'Task started' };
    case 'task_end': return { title: 'Task ended' };
    case 'step_complete': return { title: `Step completed: ${words(arg)}`, kind: 'step' };
    case 'drop': return { title: `Object dropped${tool}`, kind: 'bad' };
    case 'critical_contact': return { title: `Touched a critical structure: ${words(arg)}${tool}`, kind: 'bad' };
    case 'clip_placed': return { title: `Clip placed on ${words(arg)}` };
    case 'cut': return { title: `Cut ${words(arg)}` };
    case 'talk_start': return { title: 'Asked the attending a question', kind: 'help' };
    case 'talk_end': return { title: 'Question finished' };
    case 'overlay_answer': {
      // Marked by the server with the scorer's rule; this page only words it.
      const quiz = event.quiz;
      if (!quiz) return { title: `Answered quiz card ${event.id}: option ${event.choice + 1}`, detail: 'No record of the card shown, so it is not marked.' };
      const chosen = quiz.chosen ?? `option ${event.choice + 1}`;
      return { title: `Answered a quiz card ${quiz.correct ? 'correctly' : 'incorrectly'}`,
        detail: `${quiz.text ?? ''} Chose "${chosen}".${quiz.correct || !quiz.right_answer ? '' : ` Correct: "${quiz.right_answer}".`}${quiz.counted ? '' : ' Only the first answer to a card counts.'}`.trim(),
        kind: quiz.correct ? undefined : 'bad' };
    }
    default: return { title: event.event };
  }
}

function replayStage(attempt) {
  const { start, end } = attempt;
  const duration = Math.max(end - start, 0.001);
  const tools = Object.keys(attempt.paths).sort();
  const events = attempt.events.filter((e) => e.t >= start && e.t <= end).map((e) => ({ ...e, info: eventInfo(e, attempt) }));

  let now = start;
  let playing = false;
  let rate = 1;
  let viewMode = 'top';
  let frame = 0;
  let lastTick = 0;

  const canvas = el('canvas', { role: 'img', 'aria-label': 'Paths of the instrument tips during the attempt' });
  const ctx = canvas.getContext('2d');
  const play = el('button', { type: 'button' }, 'Play');
  const clock = el('span', { class: 'clock', 'aria-live': 'off' });
  const slider = el('input', { type: 'range', min: start, max: end, step: 0.01, value: start, 'aria-label': 'Position in the recording, in seconds' });
  const speed = el('select', { 'aria-label': 'Playback speed' }, [1, 2, 4].map((r) => el('option', { value: r }, `${r}×`)));
  const marks = el('div', { class: 'marks' });
  const viewButtons = ['top', 'side'].map((mode) => el('button', { type: 'button', 'aria-pressed': String(mode === 'top'), onclick: () => setView(mode) }, mode === 'top' ? 'From above' : 'From the side'));
  const eventList = el('ol', { class: 'events' });
  const eventItems = [];

  for (const event of events) {
    const jump = () => { seek(event.t); pause(); };
    marks.append(el('button', { type: 'button', class: event.info.kind ?? '', style: `left:${((event.t - start) / duration) * 100}%`,
      title: `${seconds(event.t)}  ${event.info.title}`, 'aria-label': `Jump to ${seconds(event.t)}: ${event.info.title}`, onclick: jump }));
    const item = el('li', {}, el('button', { type: 'button', onclick: jump },
      el('span', { class: 't' }, seconds(event.t)),
      el('span', {}, event.info.title, event.info.detail ? el('span', { class: 'detail' }, event.info.detail) : null)));
    eventItems.push(item);
    eventList.append(item);
  }
  if (!events.length) eventList.append(el('li', {}, el('button', { type: 'button', disabled: true }, el('span', { class: 't' }, ''), el('span', {}, 'No events were recorded in this attempt.'))));

  const node = el('section', { class: 'stage', 'aria-label': 'Replay' },
    el('div', { class: 'stage-top' },
      el('ul', { class: 'legend' }, tools.map((tool) => el('li', { style: `--c:${TOOL_COLORS[tool] ?? '#dbe8e4'}` }, TOOL_NAMES[tool] ?? tool)),
        el('li', { style: '--c:transparent' }, 'filled tip = jaws at least half closed')),
      el('div', { class: 'views', role: 'group', 'aria-label': 'View' }, viewButtons)),
    el('div', { class: 'canvas-wrap' }, canvas),
    el('div', { class: 'transport' }, play, el('div', { class: 'scrub' }, marks, slider), el('div', {}, clock, ' ', speed)));

  // -- geometry: one uniform scale so distances are true in both views --
  const axes = () => (viewMode === 'top' ? [1, 3, -1] : [1, 2, 1]); // [horizontal index, vertical index, vertical sign]
  function bounds() {
    const [h, v, sign] = axes();
    let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
    for (const tool of tools) for (const s of attempt.paths[tool]) {
      if (s[0] < start || s[0] > end) continue;
      const x = s[h], y = s[v] * sign;
      if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
    }
    if (!isFinite(minX)) return { minX: -0.05, maxX: 0.05, minY: -0.05, maxY: 0.05 };
    return { minX, maxX, minY, maxY };
  }

  function indexAt(samples, t) {
    let lo = 0, hi = samples.length - 1;
    while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (samples[mid][0] <= t) lo = mid; else hi = mid - 1; }
    return lo;
  }

  function draw() {
    const ratio = Math.min(window.devicePixelRatio || 1, 2);
    const { width, height } = canvas.getBoundingClientRect();
    if (!width || !height) return;
    if (canvas.width !== Math.round(width * ratio) || canvas.height !== Math.round(height * ratio)) {
      canvas.width = Math.round(width * ratio); canvas.height = Math.round(height * ratio);
    }
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
    ctx.clearRect(0, 0, width, height);

    const b = bounds();
    const pad = 28;
    const spanX = Math.max(b.maxX - b.minX, 1e-4), spanY = Math.max(b.maxY - b.minY, 1e-4);
    const scale = Math.min((width - 2 * pad) / spanX, (height - 2 * pad) / spanY);
    const offX = (width - spanX * scale) / 2, offY = (height - spanY * scale) / 2;
    const [h, v, sign] = axes();
    const px = (s) => [offX + (s[h] - b.minX) * scale, height - offY - (s[v] * sign - b.minY) * scale];

    // Scale bar: the only reference drawn, so nothing about the board is invented.
    const barMeters = [0.1, 0.05, 0.02, 0.01].find((m) => m * scale <= width * 0.3) ?? 0.01;
    ctx.strokeStyle = ctx.fillStyle = 'rgba(219,232,228,0.75)';
    ctx.lineWidth = 2;
    ctx.beginPath(); ctx.moveTo(14, height - 14); ctx.lineTo(14 + barMeters * scale, height - 14); ctx.stroke();
    ctx.font = '12px "Avenir Next", "Segoe UI", sans-serif';
    ctx.fillText(`${Math.round(barMeters * 100)} cm`, 14, height - 22);
    ctx.textAlign = 'right';
    ctx.fillText(viewMode === 'top' ? 'x across, z up the page' : 'x across, y up the page', width - 14, height - 14);
    ctx.textAlign = 'left';

    for (const tool of tools) {
      const samples = attempt.paths[tool];
      if (!samples.length) continue;
      const color = TOOL_COLORS[tool] ?? '#dbe8e4';
      const first = indexAt(samples, start), cut = indexAt(samples, now), last = indexAt(samples, end);
      const stroke = (from, to, alpha, widthPx) => {
        if (to <= from) return;
        ctx.globalAlpha = alpha; ctx.strokeStyle = color; ctx.lineWidth = widthPx; ctx.lineJoin = ctx.lineCap = 'round';
        ctx.beginPath();
        for (let i = from; i <= to; i += 1) { const [x, y] = px(samples[i]); if (i === from) ctx.moveTo(x, y); else ctx.lineTo(x, y); }
        ctx.stroke();
      };
      stroke(first, last, 0.22, 1.5);   // the whole attempt, faint
      stroke(first, cut, 0.95, 2.2);    // travelled so far
      ctx.globalAlpha = 1;
      if (samples[cut][0] <= now) {
        const [x, y] = px(samples[cut]);
        const closed = typeof samples[cut][4] === 'number' && samples[cut][4] < 0.5;
        ctx.beginPath(); ctx.arc(x, y, 7, 0, Math.PI * 2);
        ctx.fillStyle = closed ? color : '#0f2a27'; ctx.fill();
        ctx.lineWidth = 2.5; ctx.strokeStyle = color; ctx.stroke();
      }
    }
    ctx.globalAlpha = 1;
  }

  function sync() {
    slider.value = now;
    clock.textContent = `${(now - start).toFixed(2)} s of ${duration.toFixed(2)} s`;
    let current = -1;
    events.forEach((event, i) => { if (event.t <= now + 1e-6) current = i; });
    eventItems.forEach((item, i) => item.classList.toggle('now', i === current));
    draw();
  }
  function seek(t) { now = Math.min(Math.max(t, start), end); sync(); }
  function pause() { playing = false; play.textContent = now >= end ? 'Replay' : 'Play'; cancelAnimationFrame(frame); }
  function tick(stamp) {
    if (!playing) return;
    now += ((stamp - lastTick) / 1000) * rate; lastTick = stamp;
    if (now >= end) { now = end; sync(); pause(); return; }
    sync();
    frame = requestAnimationFrame(tick);
  }
  function setView(mode) {
    viewMode = mode;
    viewButtons.forEach((button, i) => button.setAttribute('aria-pressed', String(['top', 'side'][i] === mode)));
    draw();
  }

  play.addEventListener('click', () => {
    if (playing) return pause();
    if (now >= end) now = start;
    playing = true; play.textContent = 'Pause'; lastTick = performance.now();
    frame = requestAnimationFrame(tick);
  });
  slider.addEventListener('input', () => { seek(Number(slider.value)); if (playing) lastTick = performance.now(); else pause(); });
  speed.addEventListener('change', () => { rate = Number(speed.value); });

  const observer = new ResizeObserver(draw);
  return {
    node, eventList,
    start() {
      observer.observe(canvas);
      seek(end); // open on the finished trace: the whole attempt at a glance
      pause();
      stopReplay = () => { pause(); observer.disconnect(); };
    },
  };
}

// ---------- router ----------

// ---------- report pages: program director, insurer, skill record ----------
// Every figure below is counted by the server from scorer output. Practice and
// assessed attempts are always shown apart, and the level is labeled simulated.

const dash = (value, unit = '') => (value === null || value === undefined ? '—' : `${value}${unit}`);
const plural = (n, word) => `${n} ${word}${n === 1 ? '' : 's'}`;

function cellSummary(cell, mode) {
  if (!cell.attempts) return el('span', { class: 'quiet' }, '—');
  const judged = cell.attempts - cell.no_verdict;
  return el('div', {},
    el('div', {}, plural(cell.attempts, 'attempt'), judged ? `, ${cell.passes} of ${judged} passed` : ', no verdict'),
    el('div', { class: 'small quiet' },
      `Best ${dash(cell.best_time_s, ' s')}`,
      cell.simulated_level === null ? '' : ` · simulated level ${cell.simulated_level}`,
      mode === 'practice' || cell.assists ? ` · ${plural(cell.assists, 'assist')}` : '',
      cell.attempts_with_help_flag ? ` · ${cell.attempts_with_help_flag} flagged for help` : ''));
}

function notScored(items) {
  if (!items || !items.length) return null;
  return el('details', {}, el('summary', {}, `${plural(items.length, 'recording')} could not be scored and ${items.length === 1 ? 'is' : 'are'} not counted`),
    el('ul', {}, items.map((item) => el('li', {}, `${item.file}: ${item.reason}`))));
}

function requirementRows(rows, titles) {
  return rows.map((row) => el('tr', {},
    el('td', {}, titles[row.task_id] || words(row.task_id)),
    el('td', {}, modeName(row.mode)),
    el('td', { class: 'num' }, row.attempts),
    el('td', { class: 'num' }, row.longest_run_of_passes),
    el('td', { class: 'num' }, dash(row.required_consecutive_passes)),
    el('td', {}, row.met === null ? el('span', { class: 'verdict none' }, 'No sourced requirement') : row.met ? el('span', { class: 'verdict pass' }, 'Met') : el('span', { class: 'verdict fail' }, 'Not yet')),
    el('td', { class: 'small' }, row.source || 'No published source, so no line is drawn.')));
}

const requirementHead = () => el('thead', {}, el('tr', {},
  el('th', {}, 'Task'), el('th', {}, 'Mode'), el('th', { class: 'num' }, 'Attempts'), el('th', { class: 'num' }, 'Longest run of passes'),
  el('th', { class: 'num' }, 'Required in a row'), el('th', {}, 'Status'), el('th', {}, 'Source')));

async function programPage() {
  const { grid, curricula, task_titles: titles } = await getJSON('/api/program');
  const title = (task) => titles[task] || words(task);
  show(
    el('h1', {}, 'Program'),
    el('p', { class: 'lede' }, 'Each resident by task. Assessed and practice attempts are counted apart.'),
    el('p', { class: 'small quiet' }, grid.notice),
    grid.learners.length
      ? el('div', { class: 'table-wrap' }, el('table', { class: 'attempts grid' },
          el('thead', {}, el('tr', {}, el('th', {}, 'Learner'), grid.tasks.map((task) => [el('th', {}, `${title(task)}: assessed`), el('th', {}, `${title(task)}: practice`)]))),
          el('tbody', {}, grid.learners.map((learner) => el('tr', {},
            el('td', {}, el('a', { href: `#/learner/${learner}` }, learner)),
            grid.tasks.map((task) => ['assessed', 'practice'].map((mode) => el('td', {}, cellSummary(grid.cells[learner][task][mode], mode)))))))))
      : el('p', {}, 'No scored attempts yet.'),
    el('p', { class: 'small quiet' }, `${grid.level_label}. Shown only after three judged attempts. The cut points are this simulator's own and have no published source.`),
    notScored(grid.attempts_not_scored),
    curricula.map((c) => el('section', {},
      el('h2', {}, c.title || words(c.curriculum)),
      c.error ? el('p', {}, c.error) : [
        c.framework_reference ? el('p', { class: 'small quiet' }, `Framework reference: ${typeof c.framework_reference === 'string' ? c.framework_reference : JSON.stringify(c.framework_reference)}`) : null,
        Object.entries(c.learners).map(([learner, rows]) => el('details', {},
          el('summary', {}, `${learner}: ${rows.filter((r) => r.met).length} of ${rows.filter((r) => r.met !== null).length} sourced requirements met`),
          el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' }, requirementHead(), el('tbody', {}, requirementRows(rows, titles)))))),
      ])));
}

async function insurerPage() {
  const r = await getJSON('/api/insurer');
  show(
    el('h1', {}, 'Insurer report'),
    el('p', { class: 'lede' }, r.notice),
    el('p', {}, r.scope),
    el('p', {}, `${plural(r.learners, 'learner')}, ${plural(r.assessed_attempts, 'assessed attempt')}. `,
      el('a', { href: '/api/insurer.md', download: 'simulated-training-record.md' }, 'Download as a document'), ' · ',
      el('a', { href: '/api/insurer', download: 'simulated-training-record.json' }, 'Download the data (JSON)')),
    r.rows.length
      ? el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' },
          el('thead', {}, el('tr', {}, el('th', {}, 'Learner'), el('th', {}, 'Task'), el('th', { class: 'num' }, 'Attempts'), el('th', { class: 'num' }, 'Completed'),
            el('th', { class: 'num' }, 'Passed'), el('th', { class: 'num' }, 'No verdict'), el('th', { class: 'num' }, 'Simulated level'),
            el('th', { class: 'num' }, 'Best time'), el('th', { class: 'num' }, 'Median time'), el('th', { class: 'num' }, 'Assists recorded'), el('th', { class: 'num' }, 'Flagged for help'))),
          el('tbody', {}, r.rows.map((row) => el('tr', {},
            el('td', {}, el('a', { href: `#/learner/${row.learner}` }, row.learner)), el('td', {}, words(row.task_id)),
            el('td', { class: 'num' }, row.attempts), el('td', { class: 'num' }, row.completed), el('td', { class: 'num' }, row.passes),
            el('td', { class: 'num' }, row.no_verdict), el('td', { class: 'num' }, dash(row.simulated_level)),
            el('td', { class: 'num' }, dash(row.best_time_s, ' s')), el('td', { class: 'num' }, dash(row.median_time_s, ' s')),
            el('td', { class: 'num' }, row.assists), el('td', { class: 'num' }, row.attempts_with_help_flag))))))
      : el('p', {}, 'No assessed attempts have been recorded yet.'),
    el('h2', {}, 'What was measured, and where each limit comes from'),
    Object.entries(r.tasks).map(([task, t]) => el('section', {},
      el('h3', {}, words(task)),
      el('ul', {},
        t.limits.map((l) => el('li', {}, `${words(l.measure)}: ${['target', 'max'].filter((k) => l[k] !== null && l[k] !== undefined).map((k) => `${k} ${l[k]}`).join(', ')}. `, el('span', { class: 'small quiet' }, `Source: ${l.source}`))),
        t.rules.map((rule) => el('li', {}, `Rule: ${rule.rule} `, el('span', { class: 'small quiet' }, `Source: ${rule.source}`))),
        !t.limits.length ? el('li', {}, 'No sourced numeric limit yet, so attempts that follow the rules have no verdict.') : null))),
    el('h2', {}, 'Limits of this record'),
    el('ul', {}, r.limits_of_this_record.map((text) => el('li', {}, text))),
    notScored(r.attempts_not_scored));
}

async function learnerPage(id) {
  const r = await getJSON(`/api/learners/${encodeURIComponent(id)}`);
  const title = (task) => r.task_titles[task] || words(task);
  show(
    el('p', { class: 'crumb' }, el('a', { href: '#/program' }, 'Program'), ' / Skill record'),
    el('h1', {}, `Skill record: ${r.learner}`),
    el('p', { class: 'small quiet' }, r.notice),
    el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' },
      el('thead', {}, el('tr', {}, el('th', {}, 'Task'), el('th', {}, 'Assessed'), el('th', {}, 'Practice'))),
      el('tbody', {}, Object.entries(r.tasks).map(([task, cell]) => el('tr', {},
        el('td', {}, title(task)), el('td', {}, cellSummary(cell.assessed, 'assessed')), el('td', {}, cellSummary(cell.practice, 'practice'))))))),
    el('p', { class: 'small quiet' }, `${r.level_label}. Shown only after three judged attempts. The cut points are this simulator's own and have no published source.`),
    r.curricula.filter((c) => !c.error).map((c) => el('section', {},
      el('h2', {}, c.title || words(c.curriculum)),
      el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' }, requirementHead(), el('tbody', {}, requirementRows(c.rows, r.task_titles)))))),
    el('h2', {}, `Attempts (${r.attempts.length})`),
    el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' },
      el('thead', {}, el('tr', {}, el('th', {}, 'Debrief'), el('th', {}, 'Mode'), el('th', { class: 'num' }, 'Time'), el('th', { class: 'num' }, 'Assists'), el('th', {}, 'Result'))),
      el('tbody', {}, r.attempts.map((a) => el('tr', {},
        el('td', {}, el('a', { href: `#/attempt/${a.session_id}` }, title(a.task_id)), el('div', { class: 'small quiet' }, a.session_id)),
        el('td', {}, modeName(a.mode)), el('td', { class: 'num' }, dash(a.metrics.time_s, ' s')), el('td', { class: 'num' }, a.assists), el('td', {}, verdict(a.pass))))))));
}

// ---------- Your OR: upload a room scan (built by A's pipeline/build_site.py) ----------

async function sitePage() {
  const { sites } = await getJSON('/api/sites');
  const status = el('p', { role: 'status' });
  const file = el('input', { type: 'file', accept: '.glb,.obj,.ply', required: true, id: 'scan-file' });
  const id = el('input', { type: 'text', required: true, pattern: 'site_[a-z0-9_]{1,40}', placeholder: 'site_my_or3', id: 'scan-id' });
  const source = el('input', { type: 'text', required: true, minlength: 3, maxlength: 200, size: 40, placeholder: 'Dr. Lee, OR 3, Polycam LiDAR', id: 'scan-source' });
  const up = el('select', { id: 'scan-up' }, el('option', { value: 'y' }, 'Y (most phone apps)'), el('option', { value: 'z' }, 'Z'));
  const empty = el('input', { type: 'checkbox', required: true, id: 'scan-empty' });
  const button = el('button', { type: 'submit' }, 'Upload and convert');
  const form = el('form', { class: 'upload' },
    el('p', {}, el('label', { for: 'scan-file' }, 'Scan file (.glb, .obj or .ply mesh)'), file),
    el('p', {}, el('label', { for: 'scan-id' }, 'Room ID'), id),
    el('p', {}, el('label', { for: 'scan-source' }, 'Who scanned which room, with what'), source),
    el('p', {}, el('label', { for: 'scan-up' }, 'Up axis of the scan'), up),
    el('p', {}, empty, ' ', el('label', { for: 'scan-empty', class: 'inline' }, 'This scan shows an empty room: no people and no patient information on screens or boards.')),
    button, status);
  form.onsubmit = async (event) => {
    event.preventDefault();
    const scan = file.files[0];
    if (!scan) return;
    button.disabled = true;
    status.textContent = 'Converting the scan. This can take a few minutes.';
    const query = new URLSearchParams({ site_id: id.value, source: source.value, up: up.value, name: scan.name, empty_room: empty.checked ? 'yes' : 'no' });
    try {
      const response = await fetch(`/api/sites?${query}`, { method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: scan });
      const body = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(body.error || `The server answered ${response.status}.`);
      await sitePage();
      view.querySelector('[role=status]').textContent = `Room ${body.site.site_id} is ready. Choose it in the simulator.`;
      return;
    } catch (error) {
      status.textContent = error.message;
    }
    button.disabled = false;
  };
  const size = (s) => (Array.isArray(s.size_m) ? `${s.size_m.map((v) => Number(v).toFixed(1)).join(' × ')} m` : '—');
  show(
    el('h1', {}, 'Your OR'),
    el('p', { class: 'lede' }, 'Rehearse in your own operating room. Scan the empty room with a phone, upload the mesh here, and the simulator can load it.'),
    el('p', { class: 'notice' }, el('strong', {}, 'Not for clinical use.'), ' Scan an empty room only. A private scan stays on this computer in a folder that is never committed, and notes or comments stored inside the file are removed before it is saved.'),
    el('h2', {}, `Rooms (${sites.length})`),
    sites.length
      ? el('div', { class: 'table-wrap' }, el('table', { class: 'attempts' },
          el('thead', {}, el('tr', {}, el('th', {}, 'Room'), el('th', {}, 'Kept'), el('th', {}, 'Size'), el('th', { class: 'num' }, 'Triangles'), el('th', {}, 'Source'))),
          el('tbody', {}, sites.map((s) => el('tr', {},
            el('td', {}, s.site_id),
            el('td', {}, s.private ? 'Private, this computer only' : 'Shared'),
            el('td', {}, size(s), s.scale_verified ? '' : el('div', { class: 'small quiet' }, 'Size not measured')),
            el('td', { class: 'num' }, dash(s.triangles)),
            el('td', { class: 'small' }, s.source || '—', s.credit ? el('div', { class: 'quiet' }, s.credit) : null))))))
      : el('p', {}, 'No rooms yet.'),
    el('h2', {}, 'Add a room'),
    form);
}

async function route() {
  stopReplay(); stopReplay = () => {};
  stopLive();
  const hash = location.hash.replace(/^#/, '') || '/';
  const attempt = hash.match(/^\/attempt\/([A-Za-z0-9_-]+)$/);
  const learner = hash.match(/^\/learner\/([A-Za-z0-9_-]+)$/);
  const page = learner ? 'program' : hash === '/courses' ? 'courses' : hash === '/program' ? 'program' : hash === '/insurer' ? 'insurer' : hash === '/site' ? 'site' : 'home';
  document.querySelectorAll('[data-nav]').forEach((link) => {
    if (link.dataset.nav === page && !attempt) link.setAttribute('aria-current', 'page'); else link.removeAttribute('aria-current');
  });
  try {
    if (attempt) await attemptPage(attempt[1]);
    else if (learner) await learnerPage(learner[1]);
    else if (hash === '/courses') await coursesPage();
    else if (hash === '/program') await programPage();
    else if (hash === '/site') await sitePage();
    else if (hash === '/insurer') await insurerPage();
    else if (hash === '/') await homePage();
    else show(el('h1', {}, 'Page not found'), el('p', {}, 'That address does not match a page. ', el('a', { href: '#/' }, 'Go to Practice'), '.'));
  } catch (error) {
    show(problem('This page could not load', error.message));
  }
  document.title = `${view.querySelector('h1')?.textContent ?? 'Home'} | ${document.querySelector('#wordmark').textContent}`;
  window.scrollTo(0, 0);
}

getJSON('/api/catalog').then((catalog) => {
  if (catalog.product) document.querySelector('#wordmark').textContent = catalog.product;
}).catch(() => {});
// One page at a time: a slow page that finishes late must not draw over the page opened after it.
let routing = Promise.resolve();
const go = () => { routing = routing.then(route, route); };
window.addEventListener('hashchange', go);
go();
