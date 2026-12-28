--欢迎光临拉比林斯肉穴 (Welcome Labrynth Hole) — MistERA Original rework
function c99655.initial_effect(c)
	--① Send 1 Female "Labrynth" monster from hand, Deck, or face-up Monster Zone to GY; Set 1 "Labrynth Onahole" (199655) storing it
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(99655,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SSET)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,99655,EFFECT_COUNT_CODE_OATH)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetTarget(c99655.target)
	e1:SetOperation(c99655.activate)
	c:RegisterEffect(e1)
end
function c99655.tgfilter(c)
	return c:IsSetCard(SET_LABRYNTH) and c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave()
		and (not c:IsLocation(LOCATION_MZONE) or c:IsFaceup())
end
function c99655.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
		if e:GetHandler():IsLocation(LOCATION_HAND) then ft=ft-1 end
		return ft>0 and Duel.IsExistingMatchingCard(c99655.tgfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_MZONE,0,1,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_MZONE)
end
function c99655.actcon(e)
	return Duel.IsExistingMatchingCard(function(mc) return mc:IsFaceup() and mc:IsRace(RACE_FIEND) end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end
function c99655.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local res=0
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c99655.tgfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_MZONE,0,1,1,nil)
	local tc=g:GetFirst()
	local origCode,origOwner,gender
	if tc then origCode,origOwner,gender=Era.CopyIdentity(tc) end
	if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE) then
		local defVal=math.max(0,tc:GetBaseDefense())
		if Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
			local hole=Duel.CreateToken(tp,199655)
			if Duel.SSet(tp,hole)>0 then
				res=1
				Era.SetStoredCharacter(hole,c,origCode,origOwner,gender)
				hole:RegisterFlagEffect(199655,0,EFFECT_FLAG_CANNOT_DISABLE,1,defVal)
				local e1=Effect.CreateEffect(c)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
				e1:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
				e1:SetCondition(c99655.actcon)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				hole:RegisterEffect(e1)
				Era.Trigger(c,"place_hole",tc,0,c)
			end
		end
	end
	aux.LabrynthDestroyOp(e,tp,res)
end
