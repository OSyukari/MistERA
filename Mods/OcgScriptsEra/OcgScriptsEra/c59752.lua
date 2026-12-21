local s,id,S=c59752,59752,Era.Slime
function s.initial_effect(c)
	S.fusion(c)
	local n=S.effect(c,1,EFFECT_TYPE_QUICK_O,LOCATION_MZONE,EVENT_CHAINING,CATEGORY_NEGATE+CATEGORY_TODECK,s.negate)
	n:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	n:SetCondition(function(e,tp,eg,ep,ev,re,r,rp) return rp~=tp and Duel.IsChainNegatable(ev) end)
	n:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.payment,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	end)
	local a=S.effect(c,2,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,nil,s.capture)
	a:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(S.canPlace,tp,0,LOCATION_HAND+LOCATION_DECK,1,nil) end
	end)
	for _,code in ipairs({EFFECT_INDESTRUCTABLE_BATTLE,EFFECT_INDESTRUCTABLE_EFFECT}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetCode(code)
		e:SetRange(LOCATION_MZONE)
		e:SetTargetRange(LOCATION_MZONE,0)
		e:SetTarget(function(e,tc) return tc:IsAttackPos() and tc:IsSetCard(SET_SLIME) end)
		e:SetValue(1)
		c:RegisterEffect(e)
	end
end
function s.payment(c)
	return Era.IsSeedbed(c) and c:IsAbleToGrave()
end
function s.negate(e,tp,eg,ep,ev,re)
	local tc=S.choose(tp,s.payment,LOCATION_ONFIELD,LOCATION_ONFIELD,HINTMSG_TOGRAVE)
	if not tc or Duel.SendtoGrave(tc,REASON_EFFECT)==0 or not tc:IsLocation(LOCATION_GRAVE) then return end
	if Duel.NegateActivation(ev) then
		local target=re:GetHandler()
		if target:IsRelateToEffect(re) then
			target:CancelToGrave()
			Duel.SendtoDeck(target,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
		end
		Era.Trigger(e:GetHandler(),"slime_shield",tc,200)
	end
end
function s.capture(e,tp)
	for _,loc in ipairs({LOCATION_HAND,LOCATION_DECK}) do
		if Duel.IsExistingMatchingCard(S.canPlace,tp,0,loc,1,nil) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
			local tc=Duel.SelectMatchingCard(tp,S.canPlace,tp,0,loc,0,1,nil):GetFirst()
			if tc then S.place(e,tp,tc,500) end
		end
	end
end
