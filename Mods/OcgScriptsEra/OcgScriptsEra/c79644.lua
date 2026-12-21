-- Sealed Toy - Anal Plug
function c79644.initial_effect(c)
	Era.Toys.once(c,EFFECT_TYPE_TRIGGER_O,EVENT_ATTACK_ANNOUNCE,
		function(_,tp) return Duel.GetAttacker() and Duel.GetAttacker():IsControler(1-tp) end,
		function() Duel.NegateAttack() end)
end
