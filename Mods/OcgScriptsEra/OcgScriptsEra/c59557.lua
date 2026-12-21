-- An Sphreez, Negustar
local s,id=GetID()
local N=Era.Negustar
function s.initial_effect(c)
	N.xyz(c,5,39550,nil,EVENT_SUMMON_SUCCESS)
	N.ignition(c,CATEGORY_SPECIAL_SUMMON,s.valid,s.summon,true)
end
function s.filter(tc,e,tp)
	return tc:IsType(TYPE_XYZ) and tc:IsSetCard(SET_NEGUSTAR)
		and Duel.GetLocationCountFromEx(tp,tp,nil,tc)>0
		and tc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false)
end
function s.valid(e,tp)
	return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_EXTRA,0,1,nil,e,tp)
end
function s.summon(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummon(tc,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP)>0 then
		tc:CompleteProcedure()
	end
	local lock=Effect.CreateEffect(e:GetHandler())
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetCode(EFFECT_CANNOT_ACTIVATE)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(1,0)
	lock:SetValue(function(_,re)
		return re:IsActiveType(TYPE_MONSTER) and not re:GetHandler():IsAttribute(ATTRIBUTE_WIND)
	end)
	lock:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(lock,tp)
end
