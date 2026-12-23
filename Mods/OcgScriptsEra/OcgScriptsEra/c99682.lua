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
			local g=Duel.GetMatchingGroup(S.marked,tp,0,LOCATION_MZONE,nil)
			for tc in aux.Next(g) do
				S.apply(e,tc,EFFECT_CANNOT_ATTACK,RESET_EVENT+RESETS_STANDARD)
			end
			-- JP 99682 L176-178: player-only narration when marked monsters cannot attack.
			if g:GetCount()>0 and tp==0 then Era.Trigger(c,"sugar_noattack",g) end
		end
	end)
end
