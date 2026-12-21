-- Negustar Pilica
local s,id=GetID()
local N=Era.Negustar
local places=LOCATION_DECK+LOCATION_GRAVE
function s.initial_effect(c)
	N.xyz(c,3,39552,TYPE_MONSTER)
	N.ignition(c,CATEGORY_SPECIAL_SUMMON,function(e,tp)
		return s.valid(e,tp) or s.valid(e,1-tp)
	end,s.summon,true)
end
function s.filter(tc,e,p)
	return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)
		and tc:IsCanBeSpecialSummoned(e,0,p,false,false,POS_FACEUP_ATTACK)
end
function s.valid(e,p)
	return Duel.GetLocationCount(p,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.filter,p,places,0,1,nil,e,p)
end
function s.summon(e,tp)
	for _,p in ipairs({tp,1-tp}) do
		if s.valid(e,p) then
			Duel.Hint(HINT_SELECTMSG,p,HINTMSG_SPSUMMON)
			local tc=Duel.SelectMatchingCard(p,aux.NecroValleyFilter(s.filter),p,places,0,1,1,nil,e,p):GetFirst()
			if tc then Duel.SpecialSummonStep(tc,0,p,p,false,false,POS_FACEUP_ATTACK) end
		end
	end
	Duel.SpecialSummonComplete()
	local lock=Effect.CreateEffect(e:GetHandler())
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(1,0)
	lock:SetTarget(function(_,tc) return not tc:IsAttribute(ATTRIBUTE_WIND) end)
	lock:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(lock,tp)
end
