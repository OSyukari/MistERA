--烙印の餐道 (Branded Feeding Path)
function c79779.initial_effect(c)
	--① On activation (HOPT): add 1 "Bystial Host" (ビーステッドの母体) monster from Deck; if you control Aluber, also send 1 differently-named one from Deck to GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79779)
	e1:SetTarget(c79779.target)
	e1:SetOperation(c79779.activate)
	c:RegisterEffect(e1)
	--② Once per turn, Main Phase: place 1 Seed Counter on all Seedbags in your S/T Zone
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(c79779.cttg)
	e2:SetOperation(c79779.ctop)
	c:RegisterEffect(e2)
	--③ Your Dragon monsters gain 200 ATK per Seed Counter on Seedbags in your S/T Zone
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_UPDATE_ATTACK)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTargetRange(LOCATION_MZONE,0)
	e3:SetTarget(function(e,tc) return tc:IsFaceup() and tc:IsRace(RACE_DRAGON) end)
	e3:SetValue(c79779.atkval)
	c:RegisterEffect(e3)
end
function c79779.hostfilter(c)
	return c:IsSetCard(SET_BYSTIAL_HOST) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c79779.tgfilter(c,code)
	return c:IsSetCard(SET_BYSTIAL_HOST) and c:IsType(TYPE_MONSTER) and not c:IsCode(code) and c:IsAbleToGrave()
end
function c79779.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79779.hostfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function c79779.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,c79779.hostfilter,tp,LOCATION_DECK,0,1,1,nil)
	local tc=g:GetFirst()
	if tc and Duel.SendtoHand(tc,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,tc)
		if Duel.IsExistingMatchingCard(function(mc) return mc:IsFaceup() and Era.IsAluber(mc) end,tp,LOCATION_MZONE,0,1,nil)
			and Duel.IsExistingMatchingCard(c79779.tgfilter,tp,LOCATION_DECK,0,1,nil,tc:GetCode()) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
			local g2=Duel.SelectMatchingCard(tp,c79779.tgfilter,tp,LOCATION_DECK,0,1,1,nil,tc:GetCode())
			if #g2>0 then Duel.SendtoGrave(g2,REASON_EFFECT) end
		end
	end
end
function c79779.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Era.IsSeedbag,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil) end
end
function c79779.ctop(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(Era.IsSeedbag,tp,LOCATION_SZONE,LOCATION_SZONE,nil)
	for tc in aux.Next(g) do
		tc:AddCounter(COUNTER_SEED,1)
		Era.Trigger(e:GetHandler(),"feed",tc,0,e:GetHandler())
	end
end
function c79779.atkval(e,c)
	local g=Duel.GetMatchingGroup(Era.IsSeedbag,e:GetHandlerPlayer(),LOCATION_SZONE,0,nil)
	local total=0
	for tc in aux.Next(g) do
		total=total+tc:GetCounter(COUNTER_SEED)
	end
	return total*200
end
