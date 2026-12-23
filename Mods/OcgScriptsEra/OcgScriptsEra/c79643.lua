-- Sealed Toy - Vibrator
function c79643.initial_effect(c)
	Era.Toys.once(c,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,
		function(e,tp,eg,ep,ev,re,r,rp)
			return rp~=tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
		end,
		function(e,tp,eg,ep,ev)
			-- JP 79643 L156: emit narration-only cue when negating the opponent's monster effect activation.
			if Duel.NegateActivation(ev) then Era.Trigger(e:GetHandler(),"negate",nil,0) end
		end)
end
