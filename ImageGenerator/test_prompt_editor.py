"""Exercise the desktop worker without a Mods installation or writes to user settings."""
from copy import deepcopy
from io import BytesIO
import json
from pathlib import Path
import unittest
from unittest.mock import patch

import generator as g
from test_scene_rules import ACTOR, CONFIG


class EditorTests(unittest.TestCase):
    def setUp(self):
        actor = deepcopy(ACTOR)
        actor["name"] = "Example"
        actor["optional_prompts"]["naked"]["__base__"].extend([
            {"requireActorTags": ["sleeping"], "prompts": ["sleeping"]},
            {"requireActorTags": ["unconscious"], "prompts": ["closed eyes"]},
        ])
        self.characters = {"a": actor, "b": deepcopy(actor)}
        emotions = {"none": {"prompts": []}, "sleeping": {
            "actorTags": ["sleeping", "unconscious"], "prompts": ["sleeping", "closed eyes"]}}
        for mock in [
            patch.object(g, "sources", return_value=("db.json", "rules.json")),
            patch.object(g, "load_characters", return_value=("", self.characters)),
            patch.object(g, "load_emotions", return_value=("", emotions)),
            patch.object(Path, "open", side_effect=lambda *_: BytesIO(json.dumps(CONFIG).encode())),
            patch.object(Path, "is_file", return_value=True)
        ]:
            mock.start()
            self.addCleanup(mock.stop)
        self.layer = {}
        self.entry = {"type": "test", "promptDefaults": {"fields": {"location": "garden"}},
                      "slotPrompts": {"0": self.layer}}
        self.template = {"slots": [{"name": name, "category": g.UNCLASSIFIED} for name in ("a", "b")],
                         "state": "naked"}
        self.config = {"version": 3, "character": "a", "templates": {"one": self.entry}}
        self.cfg = {"templates": {"test": self.template}, "root": ".", "stages": {"full": "workflow"},
                    "workflows": {"workflow": {}}, "actionDefaults": {"camera": "far"}}
        self.request = {"mode": "promptEditor", "folder": {"config": self.config, "name": "test", "path": "."},
                        "template": "one", "slot": 0, "config": self.cfg}

    def preview(self, index=0):
        request = dict(self.request, slot=index)
        model = g.run(request)
        self.assertNotIn("error", model)
        plan = g.prepare(request)[0]
        self.assertEqual(model["fields"], {key: plan[key] for key in g.settings.FIELDS})
        for key in ("simple", "details"):
            self.assertEqual([actor[key] for actor in model["actors"]], plan[key])
        return model

    def test_slot_isolation_and_inherited_overrides(self):
        self.layer.update(fields={"location": "studio"}, actors={"0": {"flags": {"sleeping": True}}})
        saved = g.validate_config(self.config, self.characters, self.cfg["templates"])
        self.request["folder"]["config"] = json.loads(json.dumps(saved))
        model, other = self.preview(), self.preview(1)
        self.assertEqual(model["fields"]["location"], "studio")
        self.assertEqual(other["fields"]["location"], "garden")
        self.assertIn("closed eyes", model["actors"][0]["tags"])
        self.assertNotIn("halo", model["actors"][0]["tags"])
        self.assertIn("halo", other["actors"][0]["tags"])
        self.assertNotIn("sleeping", other["actors"][0]["tags"])

    def test_scene_and_actor_conditions(self):
        self.layer.update(sceneRules=True, role="receiver", partner="b", flags={"standing": True},
                          actors={"0": {"groups": {"face": True}}, "1": {"tags": {"halo": False}}})
        model = self.preview()
        self.assertIn("upright", model["scene"]["derived"])
        self.assertIn("smile", model["actors"][0]["tags"])
        self.assertNotIn("halo", model["actors"][1]["tags"])
        self.layer["flags"]["standing"] = False
        self.assertNotIn("smile", self.preview()["actors"][0]["tags"])

    def test_action_options_and_text(self):
        self.layer.update(actionId="pose", appendAction="outside")
        model = self.preview()
        self.assertEqual(model["scene"]["options"]["camera"], "far")
        self.assertEqual(model["fields"]["action"].count("outside"), 1)
        self.layer.update(options={"camera": "near"}, optionAction="pose")
        self.assertEqual(self.preview()["scene"]["options"]["camera"], "near")
        self.layer["actionId"] = ""
        self.assertEqual(self.preview()["fields"]["action"], "outside")

    def test_preset_preview_uses_final_tags(self):
        self.template.update(actorOptional=True)
        self.template["slots"][0]["actorPrompts"] = ["hat, coat"]
        self.layer.update(actors={"0": {"tags": {"hat": False, "scarf": True}}})
        self.assertEqual(self.preview()["actors"][0]["tags"], ["coat", "scarf"])

    def test_malformed_override_is_rejected(self):
        self.layer["actors"] = {"1": {"flags": {"sleeping": "false"}}}
        with self.assertRaisesRegex(ValueError, "flags"):
            g.validate_config(self.config, self.characters, self.cfg["templates"])
