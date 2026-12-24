-- 婿霊獣の繁殖祈願 / Breeding Prayer of the Groom Ritual Beasts (79734)
local s,id=GetID()
local SET_GROOM_RITUAL_BEAST=SET_GROOM_RITUAL_BEAST or 0xe81

function s.initial_effect(c)
	-- ① Add 1 "Groom Ritual Beast" monster from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.srtg)
	e1:SetOperation(s.srop)
	c:RegisterEffect(e1)
	-- ② When a card is Set to your field: banish from GY; discard 1, send 1 "Groom Ritual Beast" card from Deck to GY
	local e2a=Effect.CreateEffect(c)
	e2a:SetDescription(aux.Stringid(id,1))
	e2a:SetCategory(CATEGORY_HANDES+CATEGORY_TOGRAVE)
	e2a:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2a:SetProperty(EFFECT_FLAG_DELAY)
	e2a:SetCode(EVENT_SSET)
	e2a:SetRange(LOCATION_GRAVE)
	e2a:SetCountLimit(1,id+100000)
	e2a:SetCondition(s.setcon)
	e2a:SetCost(aux.bfgcost)
	e2a:SetTarget(s.gytg)
	e2a:SetOperation(s.gyop)
	c:RegisterEffect(e2a)
	local e2b=e2a:Clone()
	e2b:SetCode(EVENT_MSET)
	c:RegisterEffect(e2b)
	local e2c=e2a:Clone()
	e2c:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2c:SetCondition(s.spfdcon)
	c:RegisterEffect(e2c)
	local e2d=e2a:Clone()
	e2d:SetCode(EVENT_CHANGE_POS)
	e2d:SetCondition(s.posfdcon)
	c:RegisterEffect(e2d)
end

function s.srfilter(c)
	return c:IsSetCard(SET_GROOM_RITUAL_BEAST) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.srtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.srfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.srop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.srfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end

function s.setcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(Card.IsControler,1,nil,tp)
end
function s.spfdcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(function(tc) return tc:IsControler(tp) and tc:IsFacedown() end,1,nil)
end
function s.posfdcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(function(tc) return tc:IsControler(tp) and tc:IsFacedown() and tc:IsPreviousPosition(POS_FACEUP) end,1,nil)
end
function s.gyfilter(c)
	return c:IsSetCard(SET_GROOM_RITUAL_BEAST) and c:IsAbleToGrave()
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,nil,REASON_EFFECT)
			and Duel.IsExistingMatchingCard(s.gyfilter,tp,LOCATION_DECK,0,1,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_HANDES,nil,0,tp,1)
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_EFFECT+REASON_DISCARD,nil,REASON_EFFECT)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,s.gyfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoGrave(g,REASON_EFFECT)
		end
	end
end
