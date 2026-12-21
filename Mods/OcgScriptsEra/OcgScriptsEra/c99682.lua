-- Ice Cream
local S=Era.Sugar
function c99682.initial_effect(c)
	S.init(c,function(e,tp,n)
		S.redraw(1-tp)
		if n>=7 then
			S.lock(e,tp,EFFECT_CANNOT_ACTIVATE,function(_,re)
				local code=re:GetCode()
				return re:IsActiveType(TYPE_MONSTER) and re:IsHasType(EFFECT_TYPE_SINGLE)
					and (code==EVENT_SUMMON_SUCCESS or code==EVENT_SPSUMMON_SUCCESS)
			end)
		end
	end,function(e,tp)
		if S.extraSummon(e,tp) then
			for tc in aux.Next(Duel.GetMatchingGroup(S.marked,tp,0,LOCATION_MZONE,nil)) do
				S.apply(e,tc,EFFECT_CANNOT_ATTACK,RESET_EVENT+RESETS_STANDARD)
			end
		end
	end)
end
