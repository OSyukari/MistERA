-- Craft Cola
local S=Era.Sugar
function c99680.initial_effect(c)
	S.init(c,function(e,tp,n)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(Card.IsAbleToDeck),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,3,nil)
		if Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 and n>=9 then S.lock(e,tp,EFFECT_CANNOT_DRAW) end
	end,function(e,tp)
		if S.extraSummon(e,tp) then
			local g=Duel.GetMatchingGroup(S.marked,tp,0,LOCATION_MZONE,nil)
			for tc in aux.Next(g) do
				S.noMaterial(tc,RESET_EVENT+RESETS_STANDARD)
			end
			-- JP 99680 L172-174: player-only narration when marked monsters are locked from material use.
			if g:GetCount()>0 and tp==0 then Era.Trigger(c,"sugar_nomaterial",g) end
		end
	end)
end
