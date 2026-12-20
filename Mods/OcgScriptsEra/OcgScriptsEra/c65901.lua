-- The Liberalist Runs Swiftly
local s,id=c65901,65901
local sources=LOCATION_SZONE+LOCATION_GRAVE
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCountLimit(1,id)
	e:SetTarget(s.target)
	e:SetOperation(s.summon)
	c:RegisterEffect(e)
	local gy=Effect.CreateEffect(c)
	gy:SetDescription(aux.Stringid(id,1))
	gy:SetType(EFFECT_TYPE_IGNITION)
	gy:SetRange(LOCATION_GRAVE)
	gy:SetCountLimit(1,id+100000)
	gy:SetCondition(function(e,tp) return Duel.IsExistingMatchingCard(Era.MillenniumLink,tp,LOCATION_ONFIELD,0,3,nil) end)
	gy:SetCost(aux.bfgcost)
	gy:SetTarget(s.placetg)
	gy:SetOperation(function(e,tp) Era.MillenniumSelectPlace(e,tp,LOCATION_DECK,s.fairy) end)
	c:RegisterEffect(gy)
end
function s.filter(c,e,tp)
	return (not c:IsLocation(LOCATION_SZONE) or c:GetSequence()<5)
		and Era.MillenniumMonster(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(sources) and s.filter(chkc,e,tp) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingTarget(s.filter,tp,sources,0,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectTarget(tp,s.filter,tp,sources,0,1,1,nil,e,tp)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,tp,0)
end
function s.summon(e,tp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)
	end
end
function s.fairy(c,tp)
	return c:IsLevel(10) and c:IsRace(RACE_FAIRY) and c:IsCanBePlacedOnField(tp)
end
function s.placetg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.fairy,tp,LOCATION_DECK,0,1,nil,tp) end
end
