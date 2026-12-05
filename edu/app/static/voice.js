// Ask-the-attending panel: push-to-talk voice and typed questions (Contract 4).
//
// Speech-to-text and speech synthesis are the browser's own (Web Speech API):
// no key, no package and no build step. The microphone and speech live here,
// never in Unity. This file computes nothing about a score: it carries
// questions to POST /api/ask and shows the answers that come back. A spoken
// question is counted as an assist by the scorer from talk_start; a typed one
// is counted when its answer is a hint.

const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;

function el(tag, attrs = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (value === null || value === undefined || value === false) continue;
    if (key === 'class') node.className = value;
    else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
    else node.setAttribute(key, value === true ? '' : value);
  }
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    node.append(child.nodeType ? child : document.createTextNode(String(child)));
  }
  return node;
}

async function getJSON(url) {
  const response = await fetch(url);
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.error || `The server answered ${response.status}.`);
  return body;
}

async function postJSON(url, payload) {
  const response = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload) });
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.error || `The server answered ${response.status}.`);
  return body;
}

function attendingPanel(root) {
  const liveLine = el('p', { class: 'small quiet', role: 'status' }, 'Checking the live link…');
  const status = el('p', { class: 'small quiet', role: 'status' });
  const caption = el('p', { class: 'caption', 'aria-live': 'polite' });
  const logList = el('ul', { class: 'small' });
  const input = el('input', { type: 'text', size: 40, maxlength: 500, 'aria-label': 'Question for the attending', placeholder: 'Type a question for the attending' });
  const send = el('button', { type: 'submit' }, 'Ask');
  const talk = el('button', { type: 'button' }, 'Talk');
  const mic = el('button', { type: 'button' }, 'Allow microphone');
  const aloud = el('input', { type: 'checkbox', checked: true, 'aria-label': 'Speak answers aloud' });

  const say = (text) => {
    caption.textContent = text;
    if (!aloud.checked || !window.speechSynthesis) return;
    speechSynthesis.cancel();
    speechSynthesis.speak(new SpeechSynthesisUtterance(text));
  };

  const remember = (question, answer) => {
    logList.prepend(el('li', {}, el('b', {}, `You: ${question} `), `Attending: ${answer}`));
    while (logList.children.length > 5) logList.lastChild.remove();
  };

  // The task never waits for this: the answer arrives whenever it arrives.
  const ask = async (question, spoken) => {
    question = question.trim();
    if (!question) return;
    caption.textContent = 'Thinking…';
    try {
      const reply = await postJSON('/api/ask', { question, spoken });
      if (reply.text.length) {
        say(reply.text.join(' '));
        remember(question, reply.text.join(' '));
      } else if (reply.sent) {
        caption.textContent = 'Heard — the words answered the card on screen.';
        remember(question, '(answered the card on screen)');
      } else {
        caption.textContent = 'No answer was sent. Start a task first.';
      }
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
    try {
      rec.start();
      talk.textContent = 'Stop and send';
      caption.textContent = 'Listening…';
    } catch (error) { hearing = null; }
  };
  const finish = async () => {
    if (!hearing) return;
    const mine = hearing;
    mine.rec.stop();
    await Promise.race([mine.done, new Promise((resolve) => setTimeout(resolve, 1500))]);
    hearing = null;
    talk.textContent = 'Talk';
    const question = (mine.heard.join(' ') || mine.interim).trim();
    if (question) ask(question, true);
    else caption.textContent = 'Nothing was heard. Hold the talk button while you speak, or type the question.';
  };
  talk.onclick = () => { if (hearing) finish(); else listen(); };

  if (!Recognition) {
    status.textContent = 'This browser cannot turn speech into text. Typed questions work. For voice, use Chrome or Edge.';
    mic.hidden = true;
    talk.hidden = true;
  } else {
    status.textContent = 'Voice: hold the talk button in the simulator, speak, then let go — or use the Talk button here. The answer is spoken and shown here and in the headset.';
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

  // Push-to-talk is driven by the simulator's talk_start / talk_end (Contract 4):
  // B emits them while the learner holds the talk button, and this page listens
  // for exactly that span. Polls stay cheap enough to run for the whole demo.
  let talking = false;
  setInterval(async () => {
    const live = await getJSON('/api/live').catch(() => null);
    if (!live) { liveLine.textContent = 'The app server is not answering.'; return; }
    if (!live.enabled) {
      liveLine.textContent = 'The live link is off. Start the app with --live, then start a task in the simulator.';
      return;
    }
    liveLine.textContent = live.connected
      ? `Simulator connected${live.session_id ? `: ${live.session_id} (${live.task_id}, ${live.mode})` : ''}.`
      : 'Simulator not connected. Start the simulator, then a task.';
    if (live.talking && !talking) listen();
    if (!live.talking && talking) finish();
    talking = live.talking;
  }, 300);

  root.replaceChildren(
    el('section', { 'aria-label': 'Attending' },
      el('h2', {}, 'Ask the attending'),
      liveLine,
      el('p', {}, mic, ' ', talk, ' ', form),
      el('p', {}, el('label', {}, aloud, ' Speak the answer aloud')),
      caption, status, logList,
      el('p', { class: 'small quiet' }, 'In practice, each answer that helps is counted as an assist next to the score. In an assessed attempt the attending answers only about controls and safety.')));
}

attendingPanel(document.querySelector('#panel'));
