-- Sabbatrice Feast (79821)
local s,id=GetID()
local SET_SABBATRICE=SET_SABBATRICE or 0xe72
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b
function s.initial_effect(c)
	-- ① Activate: optionally add 1 Lv4 or lower "Sabbatrice" monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② "Sabbatrice" monsters you control gain 100 ATK/DEF per Malignant Counter on field & inflict piercing damage
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetRange(LOCATION_FZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_SABBATRICE))
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	local e3=e2:Clone()
	e3:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e3)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_PIERCE)
	e4:SetRange(LOCATION_FZONE)
	e4:SetTargetRange(LOCATION_MZONE,0)
	e4:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_SABBATRICE))
	c:RegisterEffect(e4)
	-- ③ Main Phase: shuffle 3 "Sabbatrice" cards from GY/banishment into Deck, then draw 1
	local e5=Effect.CreateEffect(c)
	e5:SetDescription(aux.Stringid(id,1))
	e5:SetCategory(CATEGORY_TODECK+CATEGORY_DRAW)
	e5:SetType(EFFECT_TYPE_IGNITION)
	e5:SetRange(LOCATION_FZONE)
	e5:SetCountLimit(1,id+100000)
	e5:SetTarget(s.drtg)
	e5:SetOperation(s.drop)
	c:RegisterEffect(e5)
	-- ④ End Phase (mandatory): expose non-"Sabbatrice" field monsters to aphrodisiac scent, then place Malignant Counter, Arouse & GrantTouch
	local e6=Effect.CreateEffect(c)
	e6:SetDescription(aux.Stringid(id,2))
	e6:SetCategory(CATEGORY_COUNTER)
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_FZONE)
	e6:SetCountLimit(1)
	e6:SetOperation(s.epop)
	c:RegisterEffect(e6)
end
function s.thfilter(c)
	return c:IsSetCard(SET_SABBATRICE) and c:IsType(TYPE_MONSTER) and c:IsLevelBelow(4) and c:IsAbleToHand()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end
function s.atkval(e,c)
	return Duel.GetCounter(e:GetHandlerPlayer(),LOCATION_MZONE,LOCATION_MZONE,COUNTER_MALIGNANT)*100
end
function s.tdfilter(c)
	return c:IsSetCard(SET_SABBATRICE) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsAbleToDeck()
end
function s.drtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,1)
		and Duel.IsExistingMatchingCard(s.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,3,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,3,tp,LOCATION_GRAVE+LOCATION_REMOVED)
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.drop(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.tdfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,3,3,nil)
	if #g==3 and Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
		if g:IsExists(Card.IsLocation,1,nil,LOCATION_DECK) then
			Duel.ShuffleDeck(tp)
		end
		Duel.BreakEffect()
		Duel.Draw(tp,1,REASON_EFFECT)
	end
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	-- JP 79821 L163-204: iterate controller's field then opponent's field; fire aphrodisiac mist event before applying counter & arousal.
	local targets={}
	for _,p in ipairs({tp,1-tp}) do
		for seq=0,6 do
			local tc=Duel.GetFieldCard(p,LOCATION_MZONE,seq)
			if tc and tc:IsFaceup() and not tc:IsSetCard(SET_SABBATRICE) then
				targets[#targets+1]=tc
			end
		end
	end
	for _,tc in ipairs(targets) do
		Era.Trigger(c,"endPhase",tc,400,tc)
	end
	for _,tc in ipairs(targets) do
		if tc:IsFaceup() and tc:IsLocation(LOCATION_MZONE) then
			tc:EnableCounterPermit(COUNTER_MALIGNANT,LOCATION_ONFIELD)
			tc:AddCounter(COUNTER_MALIGNANT,1)
			Era.SetAroused(tc,c)
			Era.GrantTouch(tc)
		end
	end
end
