-- Sealed Toy - Anal Plug
function c79644.initial_effect(c)
	Era.Toys.once(c,EFFECT_TYPE_TRIGGER_O,EVENT_ATTACK_ANNOUNCE,
		function(_,tp) return Duel.GetAttacker() and Duel.GetAttacker():IsControler(1-tp) end,
		function(e)
			-- JP 79644 L153: emit narration-only cue when negating the opponent's attack declaration.
			if Duel.NegateAttack() then Era.Trigger(e:GetHandler(),"negate_attack",nil,0) end
		end)
end
