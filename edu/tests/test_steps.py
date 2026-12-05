"""The instrument-per-step reference files agree with the task files and the tool list."""
import json
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
TOOLS = {"grasper_L", "grasper_R", "scissors", "clip_applier", "hook"}  # AGENTS.md 2.3


class StepTools(unittest.TestCase):
    def test_every_file_matches_its_task_and_names_known_tools_and_sources(self):
        files = sorted((REPO / "edu" / "data" / "steps").glob("*.json"))
        self.assertTrue(files)
        for path in files:
            data = json.loads(path.read_text(encoding="utf-8"))
            task = json.loads((REPO / "contracts" / "tasks" / f"{path.stem}.json").read_text(encoding="utf-8"))
            self.assertEqual((data["schema_version"], data["task_id"]), (1, path.stem))
            self.assertEqual([row["step"] for row in data["steps"]], task["steps"], path.name)
            for row in data["steps"]:
                self.assertTrue(row["tools"] and set(row["tools"]) <= TOOLS, row)
                self.assertTrue(row["basis"].strip())
                self.assertTrue(row["source"] and set(row["source"]) <= set(data["sources"]), row)
            self.assertIn("Not for clinical use", data["about"])


if __name__ == "__main__":
    unittest.main()
