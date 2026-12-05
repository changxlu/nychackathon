"""Web app server: learner home, course catalog, score page and replay.

    python -m edu.app                 # http://localhost:3000
    python -m edu.app --port 3001 --sessions sessions --sessions unity/tools/samples

Standard library only. Every number it serves comes from edu.scorer run on the
raw session file at request time (AGENTS.md 2.6): nothing is cached in a
summary, and the pages never compute a score themselves.

Routes
    GET /                         the app (static/index.html)
    GET /static/<file>            app assets
    GET /api/catalog              course catalog (catalog.json)
    GET /api/attempts             every recorded session found, scored
    GET /api/attempts/<id>        one attempt: score, metric rows, events, tool paths
    GET /api/attempts/<id>/score  the score output object alone (AGENTS.md section 3)
    GET /api/attempts/<id>/raw    the session .jsonl exactly as recorded
    GET /api/attempts/<id>/areas  five-area assessment with the learner's attempt history (simulated)
    GET /api/attempts/<id>/coaching  coaching text for the attempt (model if a key is set, else fixed tips)
    GET /api/program              program director grid and curriculum progress
    GET /api/insurer              insurer report (assessed attempts only); /api/insurer.md is the same as a document
    GET /api/learners/<id>        one learner's skill record
    GET /api/sites                operating rooms available: shared ones and this site's private scans
    POST /api/sites?site_id=&source=&up=&name=&empty_room=yes   room scan as the request body; runs pipeline/build_site.py
    GET /api/live                 live link status ({"enabled": false} without --live)
    POST /api/launch              send Contract 4 task_launch to the simulator (--live only)
    POST /api/ask                 typed or spoken question for the attending (--live only)
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from edu.judge import claude
from edu.judge.feedback import coaching
from edu.reports.history import assess_with_history
from edu.reports import collect, curriculum_progress, insurer_report, load_curriculum, program_grid, to_markdown
from edu.scorer.smoothness import motion
from edu.scorer import (cards_in_window, load_overlay_log, load_rubric, load_task, metric_rows, quiz_marks,
                        rule_results, score_file)
from . import review as case_review

APP = Path(__file__).resolve().parent
REPO = APP.parents[1]
STATIC = APP / "static"
DEFAULT_PORT = 3000  # AGENTS.md section 4, point 11
SESSION_ID = re.compile(r"[A-Za-z0-9_\-]{1,80}")
MIME = {".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8",
        ".css": "text/css; charset=utf-8", ".json": "application/json; charset=utf-8",
        ".svg": "image/svg+xml"}


class Library:
    """Finds recorded sessions on disk and scores them with edu.scorer."""

    def __init__(self, session_dirs, overlay_dirs, contracts_dir, assets_dir):
        self.session_dirs = [Path(d) for d in session_dirs]
        self.overlay_dirs = [Path(d) for d in overlay_dirs]
        self.contracts_dir = Path(contracts_dir)
        self._coaching = {}
        self._collected = None
        self._scores = (None, {})
        self._areas = (None, {})
        self.assets_dir = Path(assets_dir)
        self.catalog = json.loads((APP / "catalog.json").read_text(encoding="utf-8"))

    # -- lookup -------------------------------------------------------------

    def session_files(self) -> dict:
        """session id (file stem) -> path. Earlier folders win on a clash."""
        found = {}
        for folder in self.session_dirs:
            if not folder.is_dir():
                continue
            for path in sorted(folder.glob("*.jsonl")):
                if path.name.endswith(".overlay.jsonl") or not SESSION_ID.fullmatch(path.stem):
                    continue
                # Regular files that really live in this folder: no links out of it.
                if path.is_symlink() or not path.is_file():
                    continue
                found.setdefault(path.stem, path)
        return found

    def overlay_for(self, session_id: str, session_path: Path):
        for folder in [session_path.parent, *self.overlay_dirs]:
            candidate = folder / f"{session_id}.overlay.jsonl"
            if candidate.is_file():
                return candidate
        return None

    def catalog_view(self) -> dict:
        """The catalog, with each available task's sourced limits read from its
        task file, so no target is ever typed into a page by hand."""
        view = json.loads(json.dumps(self.catalog))
        view.pop("attempt_notes", None)
        for track in view["tracks"]:
            for task in track["tasks"]:
                path = self.contracts_dir / "tasks" / f"{task.get('task_id')}.json"
                if task.get("status") != "available" or not path.is_file():
                    continue
                task["cases"] = self.cases_for(task.get("task_id"))
                task.pop("untested_cases", None)  # carried on each case instead
                spec = load_task(path)
                zero = {name: 0 for name in spec["metrics"]}
                task["limits"] = [
                    {key: row[key] for key in ("id", "label", "unit", "target", "max", "source")}
                    for row in metric_rows(spec, zero) if row["target"] is not None or row["max"] is not None
                ]
        return view

    def cases_for(self, task_id) -> list:
        """Cases a task can run on: those whose manifest holds every structure
        the catalog says the task needs. Empty for a task with no anatomy."""
        needs = next((set(task.get("needs", [])) for track in self.catalog["tracks"] for task in track["tasks"]
                      if task.get("task_id") == task_id), set())
        found = []
        for folder in sorted(self.assets_dir.glob("case_*")) if needs else []:
            try:
                manifest = json.loads((folder / "manifest.json").read_text(encoding="utf-8"))
                have = {s.get("id") for s in manifest.get("structures", []) if isinstance(s, dict)}
            except (OSError, ValueError, AttributeError):
                continue
            info = self.case_info(folder.name, task_id)
            if needs <= have and info:
                found.append(info)
        return found

    def task_ids(self) -> list:
        """Tasks that have a Contract 3 file, so they can be launched and scored."""
        return sorted(p.stem for p in (self.contracts_dir / "tasks").glob("*.json"))

    def task_title(self, task_id: str) -> str:
        for track in self.catalog["tracks"]:
            for task in track["tasks"]:
                if task.get("task_id") == task_id:
                    return task["title"]
        return task_id

    # -- scoring ------------------------------------------------------------

    def _stamp(self) -> tuple:
        """Changes whenever a recording, an overlay log or a task file changes."""
        folders = [d for d in self.session_dirs + self.overlay_dirs if d.is_dir()]
        files = [p for d in folders for p in sorted(d.glob("*.jsonl"))] + sorted((self.contracts_dir / "tasks").glob("*.json"))
        return tuple((str(p), p.stat().st_mtime_ns) for p in files if p.is_file())

    def score(self, session_id: str, path: Path) -> dict:
        """Scored once and kept until a file changes: a score also reads the
        learner's other recordings, so rescoring every row on every page load is slow."""
        stamp = self._stamp()
        if self._scores[0] != stamp:
            self._scores = (stamp, {})
        kept = self._scores[1]
        if str(path) not in kept:
            kept[str(path)] = self._score(session_id, path)
        return json.loads(json.dumps(kept[str(path)]))  # a copy, so no caller can change the kept score

    def _score(self, session_id: str, path: Path) -> dict:
        return score_file(path, contracts_dir=self.contracts_dir, assets_dir=self.assets_dir,
                          overlay_log_path=self.overlay_for(session_id, path), history_dir=path.parent)

    def case_info(self, case_id, task_id=None):
        """Where a case's anatomy comes from, or None for a case with no scan
        (the box trainer). MR scans are flagged low confidence (AGENTS.md 4.6).
        `untested` is the catalog's reason when the simulator's owner has not
        verified this task on this case, else None."""
        if not isinstance(case_id, str) or not re.fullmatch(r"case_[0-9]{3,}", case_id):
            return None
        try:
            manifest = json.loads((self.assets_dir / case_id / "manifest.json").read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return None
        modality = manifest.get("modality") if isinstance(manifest, dict) else None
        untested = next((task.get("untested_cases", {}).get(case_id) for track in self.catalog["tracks"]
                         for task in track["tasks"] if task_id and task.get("task_id") == task_id), None)
        return {"case_id": case_id, "modality": modality, "source": manifest.get("source"),
                "low_confidence": str(modality).upper() in ("MR", "MRI"), "untested": untested}

    def summary(self, session_id: str, path: Path) -> dict:
        """One row of the attempts list. A session that cannot be scored is
        still listed, with the reason, instead of being hidden."""
        entry = {"session_id": session_id, "folder": self._shown(path.parent),
                 "note": self.catalog.get("attempt_notes", {}).get(session_id)}
        try:
            header = _first_json_line(path)
            entry.update(user_id=header.get("user_id"), task_id=header.get("task_id"),
                         case_id=header.get("case_id"), mode=header.get("mode"),
                         task_title=self.task_title(header.get("task_id")))
            entry["case"] = self.case_info(header.get("case_id"), header.get("task_id"))
            score = self.score(session_id, path)
        except Exception as err:  # one bad recording must never take the list down
            entry["error"] = self._clean(str(err) or type(err).__name__)
            return entry
        entry.update(metrics=score["metrics"], passed=score["pass"], assists=score["assists"],
                     entrustment_level=score["entrustment_level"], flags=score["flags"])
        return entry

    def attempts(self) -> list:
        return [self.summary(sid, path) for sid, path in sorted(self.session_files().items())]

    def attempt(self, session_id: str):
        path = self.session_files().get(session_id)
        if path is None:
            return None
        detail = self.summary(session_id, path)
        if "error" in detail:
            return detail
        score = self.score(session_id, path)
        task = load_task(self.contracts_dir / "tasks" / f"{score['task_id']}.json")
        overlay_path = self.overlay_for(session_id, path)
        events, paths, start, end = _replay(path)
        if overlay_path:
            # Quiz answers are marked by the scorer's own rule, never in the page.
            _, commands = load_overlay_log(overlay_path)
            answers = [e for e in events if e["event"] == "overlay_answer" and start <= e["t"] <= end]
            for event, mark in zip(answers, quiz_marks(answers, cards_in_window(commands, start, end))):
                if mark["known"]:
                    options = mark["options"] if isinstance(mark["options"], list) else []
                    pick = lambda i: options[i] if isinstance(i, int) and 0 <= i < len(options) else None
                    event["quiz"] = {"text": mark["text"], "chosen": pick(mark["choice"]),
                                     "right_answer": pick(mark["answer"]), "correct": mark["correct"],
                                     "counted": mark["counted"]}
        detail.update(score=score, steps=task["steps"], rows=metric_rows(task, score["metrics"]),
                      events=events, paths=paths, start=start, end=end, motion=motion(paths, start, end),
                      has_overlay_log=overlay_path is not None)
        detail["review"] = self.review(score, task, events, paths, start, end, self.run_scope(detail.get("user_id"), score["task_id"]))
        return detail

    def run_scope(self, user_id, task_id):
        """A kind of run that leaves steps out by design (catalog run_scopes, keyed by session user_id), or None."""
        scope = self.catalog.get("run_scopes", {}).get(user_id) if isinstance(user_id, str) else None
        return scope if isinstance(scope, dict) and scope.get("task_id") == task_id else None

    def review(self, score, task, events, paths, start, end, scope=None) -> dict:
        """The case-review figures the debrief draws (edu/app/review.py), with this procedure's history."""
        rubric_path = REPO / "edu" / "data" / "rubrics" / f"{score['task_id']}.json"
        rubric = load_rubric(rubric_path, task) if rubric_path.is_file() else None
        not_in_run = tuple((scope or {}).get("not_in_run", ()))
        return {"scope": {k: scope.get(k) for k in ("label", "not_in_run", "basis")} if scope else None,
                "steps": case_review.steps(task["steps"], events, start, end, not_in_run),
                "tools": case_review.tools(paths, start, end),
                **case_review.marks(events, start, end),
                "rules": case_review.rules(rubric, events, start, end, rule_results),
                "history": self.history(score["task_id"], len(task["steps"]))}

    def history(self, task_id: str, steps_total: int) -> dict:
        """Every scored recording of this procedure on this computer, in recorded order (edu/app/review.py)."""
        rows = []
        for sid, path in sorted(self.session_files().items()):
            try:
                header = _first_json_line(path)
                if header.get("task_id") != task_id:
                    continue
                score = self.score(sid, path)
            except Exception:  # an unscorable recording is listed on the attempts page, not charted
                continue
            not_in_run = (self.run_scope(header.get("user_id"), task_id) or {}).get("not_in_run", [])
            missing = sum(1 for f in score["flags"] if f.startswith("missing_step:") and f.split(":", 1)[1] not in not_in_run)
            steps_in_run = steps_total - len(not_in_run)
            rows.append({"session_id": sid, "at": case_review.recorded_at(sid), "mode": score["mode"],
                         "user_id": header.get("user_id"), "note": self.catalog.get("attempt_notes", {}).get(sid),
                         "time_s": score["metrics"].get("time_s"),
                         "critical_contacts": score["metrics"].get("critical_contacts"),
                         "path_m": score["metrics"].get("path_m"), "assists": score["assists"],
                         "steps_done": steps_in_run - missing, "steps_total": steps_in_run,
                         "complete": missing == 0 and "no_task_end" not in score["flags"]})
        return case_review.history(rows)

    def areas(self, session_id: str):
        """Five-area assessment with the learner's attempt history. Kept until a file changes."""
        files = self.session_files()
        if session_id not in files:
            return None
        stamp = self._stamp()
        if self._areas[0] != stamp:
            self._areas = (stamp, {})
        if session_id not in self._areas[1]:
            self._areas[1][session_id] = assess_with_history(
                session_id, files, self.overlay_for, self._areas[1].setdefault("", {}), contracts_dir=self.contracts_dir, assets_dir=self.assets_dir)
        return self._areas[1][session_id]

    def coaching(self, session_id: str):
        """Coaching in words for one attempt. The score is computed first, in
        code; a model only words it, and its text is used only if the judge's
        filter passes it. Kept per recording so a reload does not ask again."""
        path = self.session_files().get(session_id)
        if path is None:
            return None
        key = (str(path), path.stat().st_mtime_ns)
        if key not in self._coaching:
            score = self.score(session_id, path)
            task = load_task(self.contracts_dir / "tasks" / f"{score['task_id']}.json")
            rubric = load_rubric(REPO / "edu" / "data" / "rubrics" / f"{score['task_id']}.json", task)
            result = coaching(score, metric_rows(task, score["metrics"]), rubric, claude.text_provider())
            if result["source"] != "model" and result["rejected"] and any("provider failed" in r for r in result["rejected"]):
                return result  # an outage is not remembered: the next visit asks again
            self._coaching[key] = result
        return self._coaching[key]

    # -- reports -----------------------------------------------------------

    def collected(self) -> dict:
        """Every recording scored once for the report pages; rescored only when a file changes."""
        folders = [d for d in self.session_dirs if d.is_dir()]
        stamp = self._stamp()
        if self._collected is None or self._collected[0] != stamp:
            self._collected = (stamp, collect(folders, contracts_dir=self.contracts_dir, assets_dir=self.assets_dir,
                                              overlay_dirs=self.overlay_dirs))
        return self._collected[1]

    def curricula(self, found: dict) -> list:
        out = []
        for path in sorted((REPO / "edu" / "data" / "curricula").glob("*.json")):
            try:
                out.append(curriculum_progress(load_curriculum(path.stem), found["attempts"]))
            except Exception as err:  # one bad curriculum file is listed, not fatal
                out.append({"curriculum": path.stem, "error": self._clean(str(err))})
        return out

    def titles(self, found: dict) -> dict:
        return {a["task_id"]: self.task_title(a["task_id"]) for a in found["attempts"]}

    def program(self) -> dict:
        found = self.collected()
        return {"grid": program_grid(found["attempts"], found["unscored"]), "curricula": self.curricula(found),
                "task_titles": self.titles(found)}

    def insurer(self) -> dict:
        found = self.collected()
        return insurer_report(found["attempts"], found["unscored"], contracts_dir=self.contracts_dir)

    def learner(self, user_id: str):
        found = self.collected()
        mine = [a for a in found["attempts"] if a["user_id"] == user_id]
        if not mine:
            return None
        grid = program_grid(mine)
        return {"learner": user_id, "notice": grid["notice"], "level_label": grid["level_label"],
                "tasks": grid["cells"][user_id], "task_titles": self.titles(found), "attempts": mine,
                "curricula": [dict(c, rows=c["learners"].get(user_id, []), learners=None) if "learners" in c else c
                              for c in self.curricula({"attempts": mine})]}

    def raw(self, session_id: str):
        path = self.session_files().get(session_id)
        return path.read_bytes() if path else None

    @staticmethod
    def _clean(message: str) -> str:
        """Error text for the page: paths relative to the repo, not the disk."""
        return message.replace(str(REPO) + "/", "")

    def _shown(self, folder: Path) -> str:
        try:
            return str(folder.resolve().relative_to(REPO))
        except ValueError:
            return folder.name


def _first_json_line(path: Path) -> dict:
    with open(path, encoding="utf-8") as fh:
        for line in fh:
            if line.strip():
                obj = json.loads(line)
                if not isinstance(obj, dict):
                    raise ValueError("first line is not a session header")
                return obj
    raise ValueError("empty file")


def _replay(path: Path):
    """Events and tool-tip samples for the replay view, straight from the file.

    Positions are passed through untouched (Unity world space, meters). The
    scorer has already validated the file by the time this runs.
    """
    events, paths, start, end, last = [], {}, None, None, 0.0
    with open(path, encoding="utf-8") as fh:
        next(fh, None)  # header
        for line in fh:
            line = line.strip()
            if not line:
                continue
            try:
                obj = json.loads(line)
            except json.JSONDecodeError:
                break  # a cut-off last line; the scorer has flagged it
            t = obj.get("t", 0.0)
            last = max(last, t)
            if "event" in obj:
                events.append(obj)
                if obj["event"] == "task_start" and start is None:
                    start = t
                elif obj["event"] == "task_end" and end is None:
                    end = t
            elif "tool" in obj and "pos" in obj:
                x, y, z = obj["pos"]
                paths.setdefault(obj["tool"], []).append([t, x, y, z, obj.get("jaw"), obj.get("contact")])
    start = 0.0 if start is None else start
    return events, paths, start, last if end is None else end


class Handler(BaseHTTPRequestHandler):
    library: Library = None
    live = None  # a LiveBridge when the app runs with --live
    sites_root = REPO  # the folder that holds pipeline/ and the git-ignored sites/
    server_version = "edu-app"

    def do_GET(self):  # noqa: N802 (http.server naming)
        route = self.path.split("?", 1)[0]
        try:
            if route in ("/", "/index.html"):
                return self._file(STATIC / "index.html")
            if route == "/voice":
                return self._file(STATIC / "voice.html")
            if route.startswith("/static/"):
                return self._static(route[len("/static/"):])
            if route == "/api/catalog":
                return self._json(self.library.catalog_view())
            if route == "/api/attempts":
                return self._json({"attempts": self.library.attempts()})
            if route == "/api/program":
                return self._json(self.library.program())
            if route == "/api/insurer":
                return self._json(self.library.insurer())
            if route == "/api/insurer.md":
                return self._send(200, "text/markdown; charset=utf-8", to_markdown(self.library.insurer()).encode("utf-8"))
            match = re.fullmatch(r"/api/learners/([A-Za-z0-9_\-]{1,40})", route)
            if match:
                record = self.library.learner(match.group(1))
                return self._json(record or {"error": "No scored attempts for that learner."}, 200 if record else 404)
            if route == "/api/sites":
                from .sites import list_sites
                return self._json({"sites": list_sites(REPO)})
            if route == "/api/live":
                return self._json(self.live.status() if self.live else {"enabled": False})
            match = re.fullmatch(r"/api/attempts/([^/]+)(/score|/raw|/coaching|/areas)?", route)
            if match:
                return self._attempt(match.group(1), match.group(2))
            self._json({"error": "No such page."}, 404)
        except BrokenPipeError:
            pass
        except Exception as err:  # keep the demo server up whatever one request does
            self._json({"error": Library._clean(f"{type(err).__name__}: {err}")}, 500)

    def do_POST(self):  # noqa: N802
        route = self.path.split("?", 1)[0]
        try:
            if route not in ("/api/launch", "/api/ask", "/api/sites"):
                return self._json({"error": "No such page."}, 404)
            if self.headers.get("Origin") and self.headers.get("Origin").split("//")[-1] != self.headers.get("Host"):
                return self._json({"error": "Requests from another site are refused."}, 403)
            if route == "/api/sites":
                return self._site_upload()
            if self.live is None:
                return self._json({"error": "The live link is off. Start the app with --live."}, 409)
            try:
                length = int(self.headers.get("Content-Length") or 0)
                body = json.loads(self.rfile.read(min(length, 4096)) or b"{}")
                if not isinstance(body, dict):
                    raise ValueError
            except ValueError:
                return self._json({"error": "The request body must be a JSON object."}, 400)
            if route == "/api/ask":
                # "spoken" is for a question B already reported with talk_start (counted there).
                sent = self.live.ask(body.get("question", ""), spoken=body.get("spoken") is True)
                return self._json({"sent": len(sent), "text": [c.get("text") for c in sent if c.get("text")]})
            from .live import LaunchError, launch_command
            try:
                command = launch_command(body.get("task_id"), body.get("case_id"), body.get("mode"),
                                         body.get("user_id"), self.library.task_ids())
            except LaunchError as err:
                return self._json({"error": str(err)}, 400)
            cases = [case["case_id"] for case in self.library.cases_for(command["task_id"])]
            if cases and command["case_id"] not in cases:
                return self._json({"error": f"{command['task_id']} needs a case with the structures it uses: {', '.join(cases)}."}, 400)
            from edu.attending.guide import GuideError, settings_for
            level, overrides = body.get("level"), body.get("settings")
            try:
                settings_for(command["mode"], level, overrides)
            except GuideError as err:
                return self._json({"error": str(err)}, 400)
            if not self.live.launch(command, level=level, overrides=overrides):
                return self._json({"error": "The simulator is not connected. Start it, then try again."}, 503)
            self._json({"sent": command})
        except BrokenPipeError:
            pass
        except Exception as err:
            self._json({"error": Library._clean(f"{type(err).__name__}: {err}")}, 500)

    def _site_upload(self):
        from urllib.parse import parse_qs
        from . import sites
        query = {key: values[0] for key, values in parse_qs(self.path.partition("?")[2]).items()}
        try:
            length = int(self.headers.get("Content-Length") or 0)
        except ValueError:
            length = 0
        if length <= 0 or length > sites.MAX_BYTES:
            self.close_connection = True  # the body is not read
            return self._json({"error": "Choose a scan file of at most 200 MB."}, 413 if length > 0 else 400)
        data = self.rfile.read(length)
        if query.get("empty_room") != "yes":
            return self._json({"error": "Confirm that the scan shows an empty room: no people and no patient information."}, 400)
        try:
            site = sites.build(self.sites_root, query.get("site_id"), query.get("name", ""), data,
                               query.get("source"), query.get("up", "y"))
        except sites.SiteError as err:
            return self._json({"error": str(err)}, 422)
        self._json({"site": site}, 201)

    def _attempt(self, session_id, part):
        if not SESSION_ID.fullmatch(session_id):
            return self._json({"error": "That is not a session ID."}, 400)
        if part == "/raw":
            data = self.library.raw(session_id)
            if data is None:
                return self._json({"error": f"No recorded session named {session_id}."}, 404)
            return self._send(200, "application/x-ndjson; charset=utf-8", data)
        if part == "/areas":
            try:
                result = self.library.areas(session_id)
            except Exception as err:
                return self._json({"error": Library._clean(str(err) or type(err).__name__)}, 422)
            if result is None:
                return self._json({"error": f"No recorded session named {session_id}."}, 404)
            return self._json(result)
        if part == "/coaching":
            try:
                result = self.library.coaching(session_id)
            except Exception as err:
                return self._json({"error": Library._clean(str(err) or type(err).__name__)}, 422)
            if result is None:
                return self._json({"error": f"No recorded session named {session_id}."}, 404)
            return self._json({"lines": result["lines"], "source": result["source"]})
        detail = self.library.attempt(session_id)
        if detail is None:
            return self._json({"error": f"No recorded session named {session_id}."}, 404)
        if part == "/score":
            if "error" in detail:
                return self._json({"error": detail["error"]}, 422)
            return self._json(detail["score"])
        return self._json(detail)

    def _static(self, name):
        try:
            path = (STATIC / name).resolve()
            ok = STATIC.resolve() in path.parents and path.is_file()
        except (ValueError, OSError):
            ok = False
        if not ok:
            return self._json({"error": "No such file."}, 404)
        self._file(path)

    def _file(self, path: Path):
        self._send(200, MIME.get(path.suffix, "application/octet-stream"), path.read_bytes())

    def _json(self, obj, status=200):
        try:
            body = json.dumps(obj, allow_nan=False)
        except ValueError:  # a NaN or Infinity must never reach the page as broken JSON
            status, body = 500, json.dumps({"error": "A value in this recording is not a finite number."})
        self._send(status, MIME[".json"], body.encode("utf-8"))

    def _send(self, status, content_type, body: bytes):
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def log_message(self, fmt, *args):
        if not getattr(self.server, "quiet", False):
            super().log_message(fmt, *args)


def make_server(port=DEFAULT_PORT, host="127.0.0.1", session_dirs=None, overlay_dirs=None,
                contracts_dir=None, assets_dir=None, quiet=False, live=None) -> ThreadingHTTPServer:
    library = Library(
        session_dirs or [REPO / "sessions", REPO / "unity" / "tools" / "samples"],
        overlay_dirs or [REPO / "edu" / "fixtures"],
        contracts_dir or REPO / "contracts",
        assets_dir or REPO / "assets",
    )
    handler = type("BoundHandler", (Handler,), {"library": library, "live": live})
    server = ThreadingHTTPServer((host, port), handler)
    server.quiet = quiet
    return server


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m edu.app", description="Serve the training web app.")
    parser.add_argument("--port", type=int, default=DEFAULT_PORT)
    parser.add_argument("--host", default="127.0.0.1", help="use 0.0.0.0 to reach it from another device")
    parser.add_argument("--sessions", action="append", type=Path,
                        help="folder of recorded sessions; repeat for more (default: sessions and unity/tools/samples)")
    parser.add_argument("--live", action="store_true",
                        help="connect to the simulator: launch tasks and run the attending (needs websockets)")
    parser.add_argument("--sim-url", default="ws://localhost:8765", help="simulator WebSocket (default: %(default)s)")
    args = parser.parse_args(argv)
    live = None
    if args.live:
        from .live import LiveBridge
        live = LiveBridge(args.sim_url, log_dir=(args.sessions or [REPO / "sessions"])[0])
        live.start()
    server = make_server(args.port, args.host, args.sessions, live=live)
    print(f"Serving on http://{'localhost' if args.host == '127.0.0.1' else args.host}:{server.server_address[1]}"
          "  (Ctrl-C to stop)")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print()
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
