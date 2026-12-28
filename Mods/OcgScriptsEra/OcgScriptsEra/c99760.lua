-- MIA Overlord Fortress
local s,id=GetID()
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCountLimit(1,id)
	e:SetOperation(s.summon)
	c:RegisterEffect(e)
	local capture=Effect.CreateEffect(c)
	capture:SetType(EFFECT_TYPE_QUICK_O)
	capture:SetCode(EVENT_FREE_CHAIN)
	capture:SetRange(LOCATION_SZONE)
	capture:SetCategory(CATEGORY_TOGRAVE+CATEGORY_TOHAND)
	capture:SetCountLimit(1,id+100000)
	capture:SetCondition(function()
		local phase=Duel.GetCurrentPhase()
		return phase==PHASE_MAIN1 or phase==PHASE_MAIN2
	end)
	capture:SetTarget(s.target)
	capture:SetOperation(s.capture)
	c:RegisterEffect(capture)
	local create=Effect.CreateEffect(c)
	create:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	create:SetCode(EVENT_PHASE+PHASE_END)
	create:SetRange(LOCATION_SZONE)
	create:SetCountLimit(1,id+200000)
	create:SetCondition(function(e,tp) return Duel.IsPlayerCanRemove(1-tp) end)
	create:SetOperation(function(e,tp)
		if e:GetHandler():IsRelateToEffect(e) and Duel.IsPlayerCanRemove(1-tp) then
			Duel.Remove(Duel.CreateToken(1-tp,39760),POS_FACEUP,REASON_EFFECT)
		end
	end)
	c:RegisterEffect(create)
end
function s.rank4(c,e,tp)
	return c:IsSetCard(SET_MIA) and c:IsType(TYPE_XYZ) and c:IsRank(4)
		and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false)
end
function s.summon(e,tp)
	if not e:GetHandler():IsRelateToEffect(e)
		or not Duel.IsExistingMatchingCard(s.rank4,tp,LOCATION_EXTRA,0,1,nil,e,tp)
		or not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.rank4,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
	if #g>0 then Duel.SpecialSummon(g,0,tp,tp,true,false,POS_FACEUP) end
end
function s.victim(c,e)
	return c:IsFaceup() and (not c:IsType(TYPE_TOKEN) or Era.IsEraMonsterToken(c)) and Era.IsFemale(c)
		and not c:IsImmuneToEffect(e) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToGrave,tp,LOCATION_HAND,0,1,nil)
		and Duel.IsExistingMatchingCard(s.victim,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil,e) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_HAND)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,1-tp,LOCATION_MZONE+LOCATION_GRAVE)
end
function s.capture(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,Card.IsAbleToGrave,tp,LOCATION_HAND,0,1,1,nil)
	if #g==0 or Duel.SendtoGrave(g,REASON_EFFECT)==0 or not g:GetFirst():IsLocation(LOCATION_GRAVE) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.victim),tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil,e):GetFirst()
	if tc and Era.MIA.convert(tc,39761) then
		tc:TransferOwnership(tp)
		Era.Trigger(c,"torture_process",tc,500,tc)
		if Duel.SendtoHand(tc,tp,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,tc) end
	end
end
