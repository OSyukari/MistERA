"""Copy this folder into ComfyUI/custom_nodes and restart ComfyUI to install."""

from .nodes import MistEraActionRuleDefinitions, MistEraActionSelector
from .characters import MistEraCharacterSelector
from .inspector import MistEraActionDataInspector
from .scene_builder import MistEraSceneBuilder

# The desktop generator also imports these prompt functions outside ComfyUI.
import sys
if "server" in sys.modules and hasattr(sys.modules["server"], "PromptServer"):
    from server import PromptServer
    from .nodes import action_config
    from .characters import character_config
    PromptServer.instance.routes.post("/mistera/actions/config")(action_config)
    PromptServer.instance.routes.post("/mistera/characters/config")(character_config)

NODE_CLASS_MAPPINGS = {
    "MistEraActionRuleDefinitions": MistEraActionRuleDefinitions,
    "MistEraActionSelector": MistEraActionSelector,
    "MistEraCharacterSelector": MistEraCharacterSelector,
    "MistEraActionDataInspector": MistEraActionDataInspector,
    "MistEraSceneBuilder": MistEraSceneBuilder,
}
NODE_DISPLAY_NAME_MAPPINGS = {
    "MistEraActionRuleDefinitions": "MistEra Action Rule Definitions",
    "MistEraActionSelector": "MistEra Action Selector",
    "MistEraCharacterSelector": "MistEra Character Selector",
    "MistEraActionDataInspector": "MistEra Action Data Inspector",
    "MistEraSceneBuilder": "MistEra Scene Builder",
}
WEB_DIRECTORY = "./web"

__all__ = ["NODE_CLASS_MAPPINGS", "NODE_DISPLAY_NAME_MAPPINGS", "WEB_DIRECTORY"]
