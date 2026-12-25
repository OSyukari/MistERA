-- Growing Dark Magician Girl (20021)
-- JP 20021_ブラック・マジシャン・ガール・MAXバースト.ERB
local s,id=GetID()
local SET_DMG=0x30a2
local SET_MG=0x20a2

function s.initial_effect(c)
	-- Maximum Summon: Send this card + 2 other DARK Spellcaster monsters from hand to GY to Maximum Summon 120021, 120022, 120023 (cannot be chained to)
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_HAND)
	e0:SetCost(s.maxcost)
	e0:SetTarget(s.maxtg)
	e0:SetOperation(s.maxop)
	c:RegisterEffect(e0)
	-- ① Return this card from field or GY to hand; add 1 "Dark Magician Girl" or "Magician Girl" monster (except 20021) from Deck or GY to hand (HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE+LOCATION_GRAVE)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.thcost)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
end

function s.maxfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsRace(RACE_SPELLCASTER) and c:IsAttribute(ATTRIBUTE_DARK) and c:IsAbleToGraveAsCost()
end

function s.maxcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return c:IsAbleToGraveAsCost()
			and Duel.IsExistingMatchingCard(s.maxfilter,tp,LOCATION_HAND,0,2,c)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.maxfilter,tp,LOCATION_HAND,0,2,2,c)
	g:AddCard(c)
	Duel.SendtoGrave(g,REASON_COST)
end

function s.maxtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>=3 end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,3,tp,0)
	Duel.SetChainLimit(aux.FALSE)
end

function s.maxop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<3 then return end
	local core=Duel.CreateToken(tp,120021)
	local rod=Duel.CreateToken(tp,120022)
	local robe=Duel.CreateToken(tp,120023)
	if not (core and rod and robe) then return end
	Duel.SpecialSummonStep(rod,SUMMON_TYPE_SPECIAL,tp,tp,false,false,POS_FACEUP_ATTACK)
	Duel.SpecialSummonStep(robe,SUMMON_TYPE_SPECIAL,tp,tp,false,false,POS_FACEUP_DEFENSE)
	Duel.SpecialSummonStep(core,SUMMON_TYPE_SPECIAL,tp,tp,false,false,POS_FACEUP_ATTACK)
	Duel.SpecialSummonComplete()
end

function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToHandAsCost() end
	Duel.SendtoHand(c,nil,REASON_COST)
end

function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsSetCard(SET_DMG) or c:IsSetCard(SET_MG))
		and not c:IsCode(id) and c:IsAbleToHand()
end

function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,e:GetHandler()) end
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
