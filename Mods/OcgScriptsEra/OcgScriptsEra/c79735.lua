-- 婿霊獣の夜這い / Night Visit of the Groom Ritual Beasts (79735)
local s,id=GetID()
local SET_GROOM_RITUAL_BEAST=SET_GROOM_RITUAL_BEAST or 0xe81

function s.initial_effect(c)
	-- Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	-- ① Opponent cannot activate cards or effects in response to your Flip monsters' effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EVENT_CHAINING)
	e1:SetRange(LOCATION_SZONE)
	e1:SetOperation(s.chainop)
	c:RegisterEffect(e1)
	-- ② Target 1 face-down card on field; send to GY, and Set 1 "Groom Ritual Beast" card from Deck
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.settg)
	e2:SetOperation(s.setop)
	c:RegisterEffect(e2)
end

function s.chainop(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp and re:IsActiveType(TYPE_MONSTER) and re:GetHandler():IsType(TYPE_FLIP) then
		Duel.SetChainLimit(function(e,rp,tp) return rp==tp end)
	end
end

function s.fdfilter(c,e,tp)
	if not c:IsFacedown() or not c:IsAbleToGrave() then return false end
	return Duel.IsExistingMatchingCard(s.decksetfilter,tp,LOCATION_DECK,0,1,nil,e,tp,c)
end
function s.decksetfilter(c,e,tp,exceptc)
	if not c:IsSetCard(SET_GROOM_RITUAL_BEAST) then return false end
	if c:IsType(TYPE_MONSTER) then
		local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
		if exceptc and exceptc:IsControler(tp) and exceptc:IsLocation(LOCATION_MZONE) then ft=ft+1 end
		return ft>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEDOWN_DEFENSE)
	else
		if c:IsType(TYPE_FIELD) then return c:IsSSetable() end
		local st=Duel.GetLocationCount(tp,LOCATION_SZONE)
		if exceptc and exceptc:IsControler(tp) and exceptc:IsLocation(LOCATION_SZONE) and exceptc:GetSequence()<5 then st=st+1 end
		return st>0 and c:IsSSetable(true)
	end
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and s.fdfilter(chkc,e,tp) end
	if chk==0 then return Duel.IsExistingTarget(s.fdfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectTarget(tp,s.fdfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil,e,tp)
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,g,1,0,0)
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or Duel.SendtoGrave(tc,REASON_EFFECT)==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local g=Duel.SelectMatchingCard(tp,s.decksetfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp,nil)
	local sc=g:GetFirst()
	if not sc then return end
	if sc:IsType(TYPE_MONSTER) then
		if Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEDOWN_DEFENSE)>0 then
			Duel.ConfirmCards(1-tp,sc)
		end
	else
		Duel.SSet(tp,sc)
	end
end
