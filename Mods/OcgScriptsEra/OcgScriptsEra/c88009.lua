local s,id=GetID()
local X=Era.Eyes
function s.search(tc)
	return tc:IsType(TYPE_MONSTER) and (tc:IsSetCard(SET_ILLUSIONIST) or tc:IsSetCard(SET_MILLENNIUM_OCG)) and tc:IsAbleToHand()
end
function s.host(tc) return X.face(tc,88005) and #X.equips(tc)>0 end
function s.lock(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local gy=c:IsLocation(LOCATION_GRAVE)
	if chk==0 then return Duel.GetCustomActivityCount(id,tp,ACTIVITY_SPSUMMON)==0 and (not gy or c:IsAbleToRemoveAsCost()) end
	if gy then Duel.Remove(c,POS_FACEUP,REASON_COST) end
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_FIELD)
	limit:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	limit:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
	limit:SetTargetRange(1,0)
	limit:SetTarget(function(_,tc) return not tc:IsRace(X.magic) end)
	limit:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(limit,tp)
end
function s.initial_effect(c)
	Duel.AddCustomActivityCounter(id,ACTIVITY_SPSUMMON,function(tc) return tc:IsRace(X.magic) end)
	X.effect(c,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,0,function(e,tp)
		for _,zone in ipairs({LOCATION_HAND,LOCATION_DECK,LOCATION_GRAVE}) do Era.MC.create(1-tp,zone,1,188009) end
		-- JP 88009 L167-170: SEXTEXT_88009_1_1 (pass 1 when opposing duelist is female for L249-251).
		X.scene(c,"generate",c,Era.IsFemaleOpponentDuelist(tp) and 1 or 0)
		X.search(tp,s.search,LOCATION_DECK)
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end
	end,nil,s.lock)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,0,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) or not s.host(tc) then return end
		local g=X.equips(tc)
		local n=Duel.Remove(g,POS_FACEUP,REASON_EFFECT)
		if n<=0 then return end
		tc:AddCounter(X.counter,n)
		local draw=0
		for eq in aux.Next(g) do
			if eq:IsLocation(LOCATION_REMOVED) and Era.IsFemale(eq) then
				X.scene(c,"banish",eq,0,tc)
				draw=draw+1
			end
		end
		if draw>0 then Duel.Draw(tp,draw,REASON_EFFECT) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.host(chkc) end
		if chk==0 then return Duel.IsExistingTarget(s.host,tp,LOCATION_MZONE,0,1,nil) end
		Duel.SelectTarget(tp,s.host,tp,LOCATION_MZONE,0,1,1,nil)
	end,nil,s.lock):SetProperty(EFFECT_FLAG_CARD_TARGET)
end
