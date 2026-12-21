local s,id,S=c39756,39756,Era.Slime
function s.initial_effect(c)
	S.icejade(c,18494511)
	local p=Effect.CreateEffect(c)
	p:SetType(EFFECT_TYPE_FIELD)
	p:SetProperty(EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_CANNOT_DISABLE)
	p:SetCode(EFFECT_SPSUMMON_PROC)
	p:SetRange(LOCATION_HAND)
	p:SetCountLimit(1,id)
	p:SetCondition(function(e,c)
		if not c then return true end
		local tp=c:GetControler()
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.mill,tp,LOCATION_DECK,0,1,nil)
	end)
	p:SetOperation(function(e,tp)
		local tc=S.choose(tp,s.mill,LOCATION_DECK,0,HINTMSG_TOGRAVE)
		Duel.SendtoGrave(tc,REASON_COST)
		local lock=Effect.CreateEffect(c)
		lock:SetType(EFFECT_TYPE_FIELD)
		lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
		lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
		lock:SetTargetRange(1,0)
		lock:SetTarget(function(e,tc) return tc:IsLocation(LOCATION_EXTRA) and not tc:IsSetCard(SET_SLIME) end)
		lock:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(lock,tp)
	end)
	c:RegisterEffect(p)
	S.onSummon(c,1,CATEGORY_SPECIAL_SUMMON,function(e,tp)
		if not S.icePlace(e,tp) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=S.choose(tp,S.recruit,LOCATION_DECK,0,HINTMSG_SPSUMMON,e,tp)
		if tc then Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetMZoneCount(tp,c)>0 and Duel.IsExistingMatchingCard(S.recruit,tp,LOCATION_DECK,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
	end)
	local both=LOCATION_SZONE+LOCATION_GRAVE
	S.iceFusion(c,{own=both,opp=both,code=59751,first=true,shuffle=true,inherit=true})
end
function s.mill(c)
	return c:IsType(TYPE_MONSTER) and c:IsAttribute(ATTRIBUTE_WATER) and c:IsRace(RACE_ELEMENTAL) and c:IsAbleToGraveAsCost()
end
