local s,id=GetID()
local X=Era.Eyes
function s.gain()
	return 500*Duel.GetMatchingGroupCount(function(tc) return tc:IsFaceup() and tc:IsType(TYPE_MONSTER) end,0,LOCATION_REMOVED,LOCATION_REMOVED,nil)
end
function s.same(e,tc)
	return tc:GetOriginalCode()~=188009 and Duel.IsExistingMatchingCard(function(b)
		return b:IsFaceup() and b:IsType(TYPE_MONSTER) and b:GetOriginalCode()==tc:GetOriginalCode()
	end,e:GetHandlerPlayer(),0,LOCATION_REMOVED,1,nil)
end
function s.replace(tc,c,eg) return tc:IsAbleToRemove() and (tc==c or not eg:IsContains(tc)) end
function s.returnLater(c,tp,tc)
	-- JP 188005 L564-566: SEXTEXT_188005_4_1 fires whenever destruction replacement succeeds.
	X.scene(c,"shield",c)
	if tc~=c or not c:IsLocation(LOCATION_REMOVED) then return end
	local turn=Duel.GetTurnCount()
	c:RegisterFlagEffect(id,X.reset,0,1)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e:SetCondition(function() return Duel.GetTurnCount()>turn end)
	e:SetOperation(function(e)
		if c:GetFlagEffect(id)>0 and c:IsLocation(LOCATION_REMOVED) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
			Duel.SpecialSummon(c,0,tp,tp,true,true,POS_FACEUP)
		end
		e:Reset()
	end)
	e:SetReset(RESET_PHASE+PHASE_END,2)
	Duel.RegisterEffect(e,tp)
end
function s.rescue(tc,e,tp) return tc:IsFaceup() and X.female(tc) and tc:IsCanBeSpecialSummoned(e,0,tp,true,true) end
function s.initial_effect(c)
	X.single(c,EFFECT_CHANGE_CODE,88005)
	X.single(c,EFFECT_CANNOT_CHANGE_CONTROL,1)
	X.single(c,EFFECT_UPDATE_ATTACK,s.gain)
	X.single(c,EFFECT_UPDATE_DEFENSE,s.gain)
	X.effect(c,EFFECT_TYPE_QUICK_O,LOCATION_MZONE,EVENT_CHAINING,nil,function(e,tp)
		local tc=X.pick(tp,Card.IsAbleToRemove,LOCATION_GRAVE,LOCATION_GRAVE,HINTMSG_REMOVE)
		if tc and Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 then
			-- JP 188005 L515-526: female uses SEXTEXT_188005_2_1 + 全身愛撫 + 2_2; non-female uses SEXTEXT_188005_2_0 + 2_2.
			if X.female(tc) then X.scene(c,"banish",tc) else X.scene(c,"banish_other",c) end
		end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end
	end,function(e,tp,eg,ep,ev,re,r,rp) return tp~=rp and re:IsActiveType(TYPE_MONSTER) and Era.IsFemale(re:GetHandler()) end)
	local lock=Effect.CreateEffect(c)
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	lock:SetRange(LOCATION_MZONE)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(0,1)
	lock:SetTarget(function(_,tc) return tc:IsLocation(LOCATION_REMOVED) end)
	c:RegisterEffect(lock)
	X.suppress(c,s.same)
	X.replace(c,s.replace,s.returnLater)
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,LOCATION_MZONE,EVENT_PHASE+PHASE_END,4,function(e,tp)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=X.pick(tp,s.rescue,LOCATION_REMOVED,LOCATION_REMOVED,HINTMSG_SPSUMMON,e,tp)
		if tc and Duel.SpecialSummon(tc,0,tp,tp,true,true,POS_FACEUP)>0 then X.scene(c,"return",tc) end
	end,nil,function(e,tp)
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.rescue,tp,LOCATION_REMOVED,LOCATION_REMOVED,1,nil,e,tp)
	end)
end
