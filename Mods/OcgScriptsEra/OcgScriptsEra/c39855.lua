-- Sabbatrice Fallen Saint Seravie (39855)
local s,id=GetID()
local SET_SABBATRICE=SET_SABBATRICE or 0xe72
local SET_EXOSISTER=SET_EXOSISTER or 0x172
local SET_CRYSISTER=SET_CRYSISTER or 0xe07
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b
function s.initial_effect(c)
	-- ① Normal or Special Summoned: add 1 Exosister / Crysister / Sisterhood / Sabbatrice Spell from Deck or GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	local e2=e1:Clone()
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e2)
	-- ② Used as Synchro or Link Material: place 1 Malignant Counter on 1 opp face-up monster; if gendered, Arouse & GrantTouch
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_BE_MATERIAL)
	e3:SetCountLimit(1,id+100000)
	e3:SetCondition(s.ctcon)
	e3:SetTarget(s.cttg)
	e3:SetOperation(s.ctop)
	c:RegisterEffect(e3)
end
function s.thfilter(c)
	return c:IsType(TYPE_SPELL) and c:IsAbleToHand()
		and (c:IsSetCard(SET_EXOSISTER) or c:IsSetCard(SET_CRYSISTER)
			or c:IsSetCard(SET_SABBATRICE) or (Era.SET_SISTERHOOD and c:IsSetCard(Era.SET_SISTERHOOD)))
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.thfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
function s.ctcon(e,tp,eg,ep,ev,re,r,rp)
	return (r&(REASON_SYNCHRO+REASON_LINK))~=0
end
function s.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,1,1-tp,COUNTER_MALIGNANT)
end
function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	local c=e:GetHandler()
	tc:EnableCounterPermit(COUNTER_MALIGNANT,LOCATION_ONFIELD)
	tc:AddCounter(COUNTER_MALIGNANT,1)
	if Era.IsGendered(tc) then
		Era.SetAroused(tc,c)
		Era.GrantTouch(tc)
	end
end
