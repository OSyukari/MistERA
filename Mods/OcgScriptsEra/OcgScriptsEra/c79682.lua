-- Butter Cookie
local S=Era.Sugar
function c79682.initial_effect(c)
	S.init(c,function(e,tp,n)
		local function filter(tc) return tc:IsSetCard(SET_SUGAR_RUSH) and tc:IsDiscardable() end
		if not Duel.IsExistingMatchingCard(filter,tp,LOCATION_HAND,0,1,nil) or not Duel.IsPlayerCanDraw(tp,2) then return end
		if Duel.DiscardHand(tp,filter,1,1,REASON_EFFECT+REASON_DISCARD)==0 then return end
		if Duel.Draw(tp,2,REASON_EFFECT)==2 and n>=8 then
			S.lock(e,tp,EFFECT_CANNOT_SPECIAL_SUMMON,function(_,tc) return tc:IsLocation(LOCATION_EXTRA) end)
		end
	end,function(e,tp)
		if S.extraSummon(e,tp) then
			local g=Duel.GetMatchingGroup(S.marked,tp,0,LOCATION_MZONE,nil)
			if g:GetCount()>0 then
				Duel.ChangePosition(g,POS_FACEUP_DEFENSE)
				-- JP 79682 L177-179: player-only narration when marked monsters are forced to Defense.
				if tp==0 then Era.Trigger(c,"sugar_defense",g) end
			end
		end
	end)
end
