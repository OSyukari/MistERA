-- E.R.ANSOM M∀licious Ware
local s,id=GetID()
function s.initial_effect(c)
	-- Activate only while you control a Cyberse monster
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetCondition(s.actcon)
	c:RegisterEffect(e0)
	-- ① OPT during opponent's Main Phase while opp Deck has Worm: opponent chooses MC generation or wager + Worm search
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_SZONE)
	e1:SetHintTiming(0,TIMING_MAIN_END)
	e1:SetCountLimit(1)
	e1:SetCondition(s.qcon)
	e1:SetOperation(s.qop)
	c:RegisterEffect(e1)
	-- ② Protection while opponent's Deck contains E.R.ANSOM Worm
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e2:SetCondition(s.protcon)
	e2:SetValue(1)
	c:RegisterEffect(e2)
	local e3=e2:Clone()
	e3:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e3:SetValue(aux.tgoval)
	c:RegisterEffect(e3)
	-- ③ Opponent's End Phase: if opp GY has 4+ MC Normal Spells / Worms, send this card to GY and opp can add any number of Worms from Deck
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_TOGRAVE+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(s.epcon)
	e4:SetOperation(s.epop)
	c:RegisterEffect(e4)
end
function s.cybfilter(c)
	return c:IsFaceup() and c:IsRace(RACE_CYBERSE)
end
function s.actcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.cybfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.protcon(e)
	local tp=e:GetHandlerPlayer()
	return Duel.IsExistingMatchingCard(Card.IsCode,tp,0,LOCATION_DECK,1,nil,179716)
end
function s.wormthfilter(c)
	return c:IsCode(179716) and c:IsAbleToHand()
end
function s.qcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp and Duel.IsMainPhase()
		and Duel.IsExistingMatchingCard(Card.IsCode,tp,0,LOCATION_DECK,1,nil,179716)
end
function s.qop(e,tp,eg,ep,ev,re,r,rp)
	local opp=1-tp
	local canWager=Duel.GetFlagEffect(opp,99715)<3
		and Duel.IsExistingMatchingCard(s.wormthfilter,opp,LOCATION_DECK,0,1,nil)
	local op=0
	if canWager then
		op=Duel.SelectOption(opp,aux.Stringid(id,0),aux.Stringid(id,1))
	end
	if op==0 then
		local code=Era.MC.standard[Duel.GetRandomNumber(1,#Era.MC.standard)]
		local tok=Duel.CreateToken(opp,code)
		Duel.SendtoDeck(tok,opp,SEQ_DECKTOP,REASON_EFFECT)
		Era.MC.create(opp,LOCATION_HAND,1,Era.MC.standard)
	else
		Duel.RegisterFlagEffect(opp,99715,0,0,1)
		Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(opp,s.wormthfilter,opp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,opp,REASON_EFFECT)
			Duel.ConfirmCards(tp,g)
		end
	end
end
function s.gyfilter(c)
	return c:IsCode(179716) or Era.MC.normal(c)
end
function s.epcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp
		and Duel.GetMatchingGroupCount(s.gyfilter,tp,0,LOCATION_GRAVE,nil)>=4
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SendtoGrave(c,REASON_EFFECT)>0 then
		local opp=1-tp
		local g=Duel.GetMatchingGroup(s.wormthfilter,opp,LOCATION_DECK,0,nil)
		if #g>0 and Duel.SelectYesNo(opp,210) then
			Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_ATOHAND)
			local sg=g:Select(opp,1,#g,nil)
			Duel.SendtoHand(sg,opp,REASON_EFFECT)
			Duel.ConfirmCards(tp,sg)
		end
	end
end
