-- Solfachord Idol Chain Up (99645)
-- JP 99645_ドレミアイドル・緊急穴埋.ERB
local s,id=GetID()
local SET_DOREMI_IDOL=SET_DOREMI_IDOL or 0xe78

function s.initial_effect(c)
	-- ① Normal Trap (HOPT): if your "Solfachord Idol" monster leaves the field, SS up to 2 "Solfachord Idol" P monsters from Deck / face-up EX Deck
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_LEAVE_FIELD)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	-- ② GY Ignition: banish self, target 1 face-up "Solfachord Idol" monster you control and 1 face-up opp monster; make opp monster its Fan
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.fantg)
	e2:SetOperation(s.fanop)
	c:RegisterEffect(e2)
end

function s.cfilter(c,tp)
	return c:IsPreviousPosition(POS_FACEUP) and c:IsPreviousControler(tp)
		and c:IsPreviousLocation(LOCATION_MZONE) and c:IsPreviousSetCard(SET_DOREMI_IDOL)
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.cfilter,1,nil,tp)
end
function s.spfilter(c,e,tp)
	if not (c:IsSetCard(SET_DOREMI_IDOL) and c:IsType(TYPE_PENDULUM) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)) then
		return false
	end
	if c:IsLocation(LOCATION_EXTRA) then
		return c:IsFaceup() and Era.GetLocationCountFromExFree(tp,tp,nil,c)>0
	end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_EXTRA)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	for i=1,2 do
		local g=Duel.GetMatchingGroup(s.spfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,nil,e,tp)
		if #g==0 then break end
		if i==2 and not Duel.SelectYesNo(tp,aux.Stringid(id,1)) then break end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sg=g:Select(tp,1,1,nil)
		Era.SpecialSummonFromExFree(sg,0,tp,tp,false,false,POS_FACEUP)
	end
end

function s.idolfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DOREMI_IDOL) and c:IsType(TYPE_MONSTER)
end
function s.fantg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return false end
	if chk==0 then return Duel.IsExistingTarget(s.idolfilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g1=Duel.SelectTarget(tp,s.idolfilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g2=Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
	e:SetLabelObject(g1:GetFirst())
end
function s.fanop(e,tp,eg,ep,ev,re,r,rp)
	local idol=e:GetLabelObject()
	local tg=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS)
	local opp=tg:GetFirst()
	if opp==idol then opp=tg:GetNext() end
	if idol and idol:IsRelateToEffect(e) and idol:IsFaceup()
		and opp and opp:IsRelateToEffect(e) and opp:IsFaceup() then
		Era.Doremi.AddFan(idol,tp,opp,idol:GetOriginalCode())
	end
end
