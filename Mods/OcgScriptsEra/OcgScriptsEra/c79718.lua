-- E.R.ANSOM Trojan Code 2
local s,id=GetID()
function s.initial_effect(c)
	-- ① Shuffle 1 Cyberse monster from hand into Deck; if opp Deck has Worm, lock 1 card with E.R.ANSOM Card Lock, else search Worm Pass
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCost(s.cost)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② GY ignition: vanish 3 banished Worm or MC Normal Spells of opponent; return to hand and gain 900 LP
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_RECOVER)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(s.thcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end
function s.cfilter(c)
	return c:IsRace(RACE_CYBERSE) and c:IsType(TYPE_MONSTER) and c:IsAbleToDeckAsCost()
end
function s.passfilter(c)
	return c:IsCode(79716) and c:IsAbleToHand()
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_HAND,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.cfilter,tp,LOCATION_HAND,0,1,1,nil)
	Duel.ConfirmCards(1-tp,g)
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		if Duel.IsExistingMatchingCard(Card.IsCode,tp,0,LOCATION_DECK,1,nil,179716) then
			return Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0
				and Duel.GetFieldGroupCount(tp,0,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA)>0
		end
		return Duel.IsExistingMatchingCard(s.passfilter,tp,LOCATION_DECK,0,1,nil)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.IsExistingMatchingCard(Card.IsCode,tp,0,LOCATION_DECK,1,nil,179716) then
		if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return end
		local g=Duel.GetFieldGroup(tp,0,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA)
		if #g==0 then return end
		Duel.ConfirmCards(tp,g)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CODE)
		local sc=g:Select(tp,1,1,nil):GetFirst()
		Duel.ShuffleDeck(1-tp)
		if not sc then return end
		local lock=Duel.CreateToken(1-tp,179718)
		if Duel.MoveToField(lock,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
			local code=sc:GetOriginalCode()
			lock:RegisterFlagEffect(179718,RESET_EVENT+RESETS_STANDARD,0,1,code)
			Duel.Hint(HINT_CODE,tp,code)
		end
	else
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.passfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
end
function s.vanfilter(c)
	return c:IsFaceup() and (c:IsCode(179716) or Era.MC.normal(c))
end
function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.vanfilter,tp,0,LOCATION_REMOVED,3,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.vanfilter,tp,0,LOCATION_REMOVED,3,3,nil)
	Duel.SendtoDeck(g,nil,-2,REASON_COST)
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToHand() end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,e:GetHandler(),1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,900)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SendtoHand(c,nil,REASON_EFFECT)>0 then
		Duel.Recover(tp,900,REASON_EFFECT)
	end
end
