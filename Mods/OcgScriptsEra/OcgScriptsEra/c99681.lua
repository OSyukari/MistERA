-- Lemon Squash
local S=Era.Sugar
function c99681.initial_effect(c)
	S.init(c,function(e,tp,n)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local g=Duel.SelectMatchingCard(tp,function(tc)
			return tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsDestructable()
		end,tp,0,LOCATION_SZONE,1,1,nil)
		if Duel.Destroy(g,REASON_EFFECT)>0 and n>=5 then
			local hand=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
			if hand:GetCount()>0 then Duel.SendtoGrave(hand:RandomSelect(tp,1),REASON_EFFECT+REASON_DISCARD) end
		end
	end,function(e,tp,tc)
		S.disable(e,tc,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		local n=math.min(Duel.GetLocationCount(tp,LOCATION_MZONE),Duel.GetMatchingGroupCount(S.marked,tp,0,LOCATION_MZONE,nil))
		if Duel.IsPlayerAffectedByEffect(tp,59822133) then n=math.min(n,1) end
		local function filter(mc) return mc:IsSetCard(SET_SUGAR_RUSH) and mc:IsCanBeSpecialSummoned(e,0,tp,false,false) end
		if n>0 and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(filter),tp,LOCATION_GRAVE,0,1,nil)
			and Duel.SelectYesNo(tp,aux.Stringid(99681,3)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(filter),tp,LOCATION_GRAVE,0,1,n,nil)
			Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
		end
	end)
end
