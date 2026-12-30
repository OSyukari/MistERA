import json
import unittest
from unittest.mock import patch

import generator as worker
import workflow_modes as modes
from test_png_prompts import IMAGE


def node(kind, title="", **inputs):
    return {"class_type": kind, "inputs": inputs, "_meta": {"title": title}}


def workflow():
    graph = {
        "20": node("PreviewImage", images=["471", 0]),
        "471": node("Any Switch (rgthree)", any_01=["41", 0], any_02=["473", 0], any_03=["481", 0]),
        "44": node("ttN text7BOX_concat", "FINAL PROMPT 1", text1="$scene$"),
        "34": node("ttN text7BOX_concat", "FINAL PROMPT 2", text1=["44", 7], text2="$actions$"),
    }
    for key in ("41", "473", "481"):
        graph[key] = node("KSampler", steps=20, positive=["44" if key == "481" else "34", 7])
    return graph


def plan(stage):
    return dict(stage=stage, workflow="Moss", scene="sky", action="jump", seed=19, simple=[], details=[],
                loras=[], composition="", location="", negative="", folderPath=".", folder="test", slot=0, template="test")


class ModeTests(unittest.TestCase):
    def setUp(self):
        self.profile = {"file": "example.json", "captures": modes.detect_captures(workflow()), "modes": {
            stage: {"switches": {"471": route}, "inputs": {"481": {"steps": 5}}}
            for stage, route in zip(worker.STAGES, ("any_03", "any_02", "any_01"))}}

    @patch.object(worker, "workflow_path", return_value=("example.json", False))
    @patch.object(worker, "load_graph", side_effect=lambda _: workflow())
    def test_routes_and_legacy(self, *_):
        for stage, expected in zip(worker.STAGES, ("481", "473", "41")):
            graph, output = worker.graph_for(plan(stage), self.profile)
            self.assertEqual(output, "20")
            self.assertEqual(set(graph) & {"481", "473", "41"}, {expected})
            self.assertEqual(graph[expected]["inputs"]["steps"], 5 if stage == "pose" else 20)
            self.assertEqual(graph["34"]["inputs"]["text2"], "jump")
        original, _ = worker.graph_for(plan("pose"), {})
        self.assertEqual(original, {**workflow(), "34": node("ttN text7BOX_concat", "FINAL PROMPT 2",
                                  text1=["44", 7], text2="jump"), "44": node("ttN text7BOX_concat", "FINAL PROMPT 1", text1="sky")})

    def test_layout_after_stage_selection(self):
        def source(_):
            graph = workflow()
            graph["size"] = node("TTResolutionSelector", resolution="832x1216 (13:19)",
                                 use_custom_resolution=False, custom_width=1024, custom_height=1024)
            graph["latent"] = node("EmptyLatentImage", width=["size",0], height=["size",1])
            graph["scale"] = node("LatentUpscaleBy", samples=["latent",0], scale_by=1.35)
            for key in ("41","473","481"):
                graph[key]["inputs"]["latent_image"] = ["scale" if key == "41" else "latent",0]
            return graph
        with (patch.object(worker,"workflow_path",return_value=("example.json",False)),
              patch.object(worker,"load_graph",side_effect=source)):
            for stage in worker.STAGES:
                p = plan(stage)
                original,_ = worker.graph_for(p,self.profile)
                self.assertEqual(p["workflowSize"], (832,1216))
                self.assertEqual(original["size"],source(None)["size"])
                p["baseLayout"] = dict(name="Landscape",width=1216,height=832)
                graph,_ = worker.graph_for(p,self.profile)
                inputs = graph["size"]["inputs"]
                self.assertIs(inputs["use_custom_resolution"],True)
                self.assertEqual((inputs["custom_width"],inputs["custom_height"]),(1216,832))
                if stage == "full":
                    self.assertEqual(graph["scale"]["inputs"]["scale_by"],1.35)
            with self.assertRaisesRegex(ValueError,"TTResolutionSelector"):
                worker.apply_base_layout(workflow(),p)

    def test_invalid_configuration(self):
        for bad in ({"switches": {"471": "any_09"}}, {"inputs": {"481": {"positive": 3}}},
                    {"inputs": {"41": {"steps": "three"}}}):
            with self.assertRaises(ValueError):
                modes.configure(workflow(), bad)
        with self.assertRaises(ValueError):
            modes.read_captures({}, {"Prompt": "missing"})

    def test_render_errors_identify_node_and_cause(self):
        body = json.dumps({"error": {"message": "Validation failed"}, "node_errors": {
            "42": {"class_type": "Loader", "errors": [{"message": "Invalid value", "details": "Missing model"}]}}})
        self.assertEqual(worker.validation_error(body), "Node 42 (Loader): Invalid value — Missing model")
        self.assertEqual(worker.validation_error("Server unavailable"), "Server unavailable")
        error = {"node_id": "472", "node_type": "Sampler", "exception_message": "Out of memory"}
        for history, expected in [
            ({"status": {"status_str": "error", "messages": [["execution_error", error]]}},
             "ComfyUI node 472 (Sampler): Out of memory"),
            ({"outputs": {}}, "output 20 returned 0 images"),
            ({"outputs": {"20": {"images": [{}, {}]}}}, "output 20 returned 2 images"),
        ]:
            with patch.object(worker, "http", side_effect=[b'{"prompt_id":"job"}', json.dumps({"job": history})]):
                with self.assertRaises(ValueError) as failure:
                    worker.render_comfy("http://example.invalid", {}, "20", {})
                self.assertIn(expected, str(failure.exception))
                self.assertIn("Job job", str(failure.exception))

    def test_job_to_preview_and_viewer(self):
        def http(url, payload=None):
            if url.endswith("/prompt"):
                probes = [n["inputs"]["source"] for n in payload["prompt"].values() if n["class_type"] == "PreviewAny"]
                self.assertEqual(probes, [["44", 7], ["34", 7]])
                return b'{"prompt_id":"job"}'
            if url.endswith("/history/job"):
                return json.dumps({"job": {"outputs": {
                    "20": {"images": [{"filename": "out.png", "type": "temp", "subfolder": ""}]},
                    "mistera_prompt_0": {"text": ["actual 1"]}, "mistera_prompt_1": {"text": ["actual 2"]}}}}).encode()
            return IMAGE

        request = dict(mode="pose", config={"endpoint": "http://example.invalid", "root": "."}, dataDir=".")
        with (patch.object(worker, "prepare", return_value=(plan("pose"), self.profile, {})),
              patch.object(worker, "workflow_path", return_value=("example.json", False)),
              patch.object(worker, "load_graph", return_value=workflow()), patch.object(worker, "http", http),
              patch.object(worker, "save_preview", return_value={"file": "out.png"}) as save,
              patch.object(worker.Path, "mkdir"), patch.object(worker.Path, "write_text")):
            worker.run(request)
        image = save.call_args.args[2]
        with patch.object(worker.Path, "is_file", return_value=True), patch.object(worker.Path, "read_bytes", return_value=image):
            for fields in ({"path": "folder/out.png"}, {"preview": "out.png"}):
                record = worker.run({**request, **fields, "mode": "imagePrompts"})["record"]
                self.assertEqual(record, dict(stage="pose", workflow="Moss", seed=19,
                                 prompts={"FINAL PROMPT 1": "actual 1", "FINAL PROMPT 2": "actual 2"}))
            with self.assertRaises(ValueError):
                worker.run({**request, "mode": "imagePrompts", "preview": "../out.png"})
