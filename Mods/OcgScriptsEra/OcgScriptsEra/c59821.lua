-- Sabbatrice Maiden Pope Seravie (59821)
local s,id=GetID()
local SET_SABBATRICE=SET_SABBATRICE or 0xe72
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroProcedure(c,aux.FilterBoolFunction(Card.IsSetCard,SET_SABBATRICE),aux.NonTuner(nil),1)
	-- ① Face-up "Sabbatrice Feast" (79821) you control cannot be targeted or destroyed by card effects
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(LOCATION_FZONE+LOCATION_SZONE,0)
	e1:SetTarget(s.prottg)
	e1:SetValue(1)
	c:RegisterEffect(e1)
	local e2=e1:Clone()
	e2:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	c:RegisterEffect(e2)
	-- ② Main Phase: SS 1 gendered monster from Deck or GY; if non-Sabbatrice, add Malignant Counter, Arouse & GrantTouch
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id)
	e3:SetTarget(s.sptg)
	e3:SetOperation(s.spop)
	c:RegisterEffect(e3)
end
function s.prottg(e,c)
	return c:IsFaceup() and c:IsCode(79821)
end
function s.spfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and Era.IsGendered(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		if not tc:IsSetCard(SET_SABBATRICE) then
			local c=e:GetHandler()
			tc:EnableCounterPermit(COUNTER_MALIGNANT,LOCATION_ONFIELD)
			tc:AddCounter(COUNTER_MALIGNANT,1)
			Era.SetAroused(tc,c)
			Era.GrantTouch(tc)
		end
	end
end
