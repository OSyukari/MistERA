-- Sealed Toy - Clit Sucker
function c79642.initial_effect(c)
	Era.Toys.once(c,EFFECT_TYPE_TRIGGER_F,EVENT_PHASE+PHASE_END,
		function(_,tp) return Duel.GetTurnPlayer()~=tp and Duel.IsExistingMatchingCard(Card.IsAbleToGrave,tp,0,LOCATION_HAND,1,nil) end,
		function(e,tp)
			Duel.Hint(HINT_SELECTMSG,1-tp,HINTMSG_TOGRAVE)
			local g=Duel.SelectMatchingCard(1-tp,Card.IsAbleToGrave,1-tp,LOCATION_HAND,0,1,1,nil)
			if #g>0 then Era.Trigger(e:GetHandler(),"discard",nil,0) end
			Duel.SendtoGrave(g,REASON_EFFECT)
		end)
end
