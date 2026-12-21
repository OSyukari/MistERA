-- Castella
local S=Era.Sugar
function c79681.initial_effect(c)
	S.init(c,function(e,tp,n)
		local g=Duel.GetDecktopGroup(tp,3)
		if g:GetCount()<3 then return end
		Duel.ConfirmCards(1-tp,g)
		local sg=g:Filter(function(tc) return tc:IsSetCard(SET_SUGAR_RUSH) and tc:IsAbleToHand() end,nil)
		local added=false
		if sg:GetCount()>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local pick=sg:Select(tp,1,1,nil)
			added=Duel.SendtoHand(pick,nil,REASON_EFFECT)>0
			if added then Duel.ConfirmCards(1-tp,pick) end
		end
		Duel.ShuffleDeck(tp)
		if n>=3 then
			for _,code in ipairs({EFFECT_INDESTRUCTABLE_EFFECT,EFFECT_CANNOT_BE_EFFECT_TARGET}) do
				local m=Effect.CreateEffect(c)
				m:SetType(EFFECT_TYPE_FIELD)
				m:SetCode(code)
				m:SetTargetRange(LOCATION_SZONE,0)
				m:SetTarget(function(_,tc) return S.trip(tc) end)
				m:SetValue(1)
				m:SetReset(RESET_PHASE+PHASE_END)
				Duel.RegisterEffect(m,tp)
			end
		end
	end,function(e,tp,tc)
		local reset=RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END
		S.disable(e,tc,reset)
		S.noMaterial(tc,reset)
		S.spawn(e,tp,2)
	end)
end
