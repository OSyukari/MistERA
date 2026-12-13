from io import BytesIO
import json
from pathlib import Path
import unittest
from unittest.mock import patch

import generator  # Sets up the same shared module paths as the shipped worker.
import scene_rules
from mistera_action_selector.actor_package import character_prompts, register_character
from mistera_action_selector.nodes import MistEraActionSelector
from mistera_action_selector.scene_builder import MistEraSceneBuilder


CONFIG = {
    "prompt_action_option_rules": {"camera": ["near", "far"]},
    "prompt_actor_groups": ["face", "hands"],
    "prompt_derived_tags": [{"all": ["standing"], "add": ["upright"]}],
    "prompt_composition_rules": {"id": "pose", "all": ["upright"], "prompts": ["standing pose"]},
    "prompt_composite_action_rules": [{
        "id": "pose", "actionTags": ["standing"],
        "actions": [{"id": "action", "all": ["together"], "roles": {"doer": "actDoer", "receiver": "actReceiver"}}],
        "prompts": ["$doer.face$"],
        "options": {"camera": [{"id": "near", "prompts": ["near"]}, {"id": "far", "prompts": ["far"]}]}
    }]
}
ACTOR = {
    "actor_tags": ["human"], "short_prompt": "person", "support_prompt": "person",
    "main_clothed_prompt": "coat", "main_naked_prompt": "person",
    "optional_prompts": {"naked": {
        "__base__": [{"excludeActorTags": ["unconscious"], "prompts": ["halo"]}],
        "face": [{"requireAnyActorTags": ["standing", "waving"], "prompts": ["smile"]}],
        "hands": [{"requireActorTags": ["waving"], "prompts": ["open hand"]}],
    }}
}


class SceneRuleTests(unittest.TestCase):
    def setUp(self):
        stream = patch.object(Path, "open", side_effect=lambda *_: BytesIO(json.dumps(CONFIG).encode()))
        stream.start()
        self.addCleanup(stream.stop)
        self.data = scene_rules.select("config.json", "pose", {"camera": "auto"}, {"camera": "far", "unused": "old"}, 6)
        for i in range(2):
            self.data = register_character(self.data, str(i), ACTOR, is_doer=i == 0, is_receiver=i == 1,
                                           registration_id=str(i))

    def test_catalog_and_node_parity(self):
        catalog = scene_rules.catalog("config.json")
        self.assertEqual(catalog["actions"], {"pose": {"camera": ["near", "far"]}})
        self.assertEqual(catalog["derived"], ["upright"])
        self.assertEqual(catalog["tags"], ["standing", "together", "upright"])
        direct = MistEraActionSelector().select("config.json", "pose", '{"pose":{"camera":"far"}}', seed=6)["result"][3]
        for i in range(2):
            direct = register_character(direct, str(i), ACTOR, is_doer=i == 0, is_receiver=i == 1, registration_id=str(i))
        data, info = scene_rules.edit(self.data, {}, [{}, {}], 6)
        self.assertEqual(data, direct)
        self.assertEqual(info["options"], {"camera": "far"})
        self.assertEqual(info["rules"], ["composition:pose"])
        self.assertEqual(info["derived"], ["upright"])
        self.assertEqual(scene_rules.prompts(data, ACTOR, 0, {}), character_prompts(direct, ACTOR, "0"))
        self.assertEqual(MistEraSceneBuilder().build(data), ("smile, far", "standing pose"))
        json.dumps(info)

    def test_source_and_derived_toggles(self):
        for flag in ("upright", "standing"):
            data, info = scene_rules.edit(self.data, {flag: False}, [{}, {}], 6)
            self.assertNotIn("upright", info["tags"])
            self.assertNotIn("standing pose", MistEraSceneBuilder().build(data)[1])
        data, info = scene_rules.edit(self.data, {"standing": False, "upright": True}, [{}, {}], 6)
        self.assertIn("standing pose", MistEraSceneBuilder().build(data)[1])
        self.assertEqual(self.data["root_action_tags"], ["standing"])

    def test_actor_controls_are_local_to_registration(self):
        for first in ({"groups": {"face": False}}, {"flags": {"standing": False}}):
            second = {"groups": {"hands": True}, "flags": {"waving": True}}
            data, info = scene_rules.edit(self.data, {}, [first, second], 6)
            self.assertNotIn("smile", scene_rules.prompts(data, ACTOR, 0, first)[1])
            self.assertNotIn("hands", info["actors"][0]["groups"])
            self.assertIn("hands", info["actors"][1]["groups"])
            self.assertIn("open hand", scene_rules.prompts(data, ACTOR, 1, second)[1])
            self.assertEqual(MistEraSceneBuilder().build(data)[0], "far, open hand")

    def test_manual_without_action(self):
        controls = {"flags": {"unconscious": True, "waving": True}, "groups": {"hands": True}}
        self.assertEqual(scene_rules.prompts(None, ACTOR, 0, controls)[1], "person, open hand")
        self.assertEqual(scene_rules.prompts(None, ACTOR, 0, {})[1], "person, halo")
