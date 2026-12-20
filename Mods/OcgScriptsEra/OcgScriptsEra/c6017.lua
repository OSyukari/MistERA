-- Sisterhood Mari
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	tr.sister(c)
	c:RegisterEffect(tr.effect(c,2,tr.trigger,EVENT_SPSUMMON_SUCCESS,nil,s.summon,s.canSummon))
end
function s.filter(c,e,tp) return c:IsLevel(3) and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.canSummon(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil,e,tp)
end
function s.summon(e,tp)
	local c=e:GetHandler()
	tr.lock(c,tp,true)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
		local stop=Effect.CreateEffect(c)
		stop:SetType(EFFECT_TYPE_FIELD)
		stop:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		stop:SetCode(EFFECT_CANNOT_ACTIVATE)
		stop:SetTargetRange(1,1)
		stop:SetValue(function(_,re)
			local code=re:GetCode()
			return re:GetHandler()==tc and (code==EVENT_SUMMON_SUCCESS or code==EVENT_SPSUMMON_SUCCESS)
		end)
		stop:SetReset(RESET_EVENT+RESETS_STANDARD)
		stop:SetRange(LOCATION_MZONE)
		tc:RegisterEffect(stop)
		tr.returnLater(c,tc,tp)
		Duel.SpecialSummonComplete()
	end
end
