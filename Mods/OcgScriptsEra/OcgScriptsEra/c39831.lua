-- Rookie Solfachord Idol Dreamia (39831)
-- JP 39831_新米ドレミアイドル・ドリーミア.ERB
local s,id=GetID()
local SET_DOREMI_IDOL=SET_DOREMI_IDOL or 0xe78

function s.initial_effect(c)
	Era.Doremi.RegisterPendulumEffect(c,id,true)
	-- ① Ignition from face-up Extra Deck: if you control a "Solfachord Idol" monster, SS this card
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_EXTRA)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	-- Hidden End Phase: FansAttack when alone with her fan
	Era.Doremi.RegisterFansAttack(c,id)
end

function s.cfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DOREMI_IDOL) and c:IsType(TYPE_MONSTER)
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsFaceup()
		and Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Era.GetLocationCountFromExFree(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_EXTRA)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsFaceup() and Era.GetLocationCountFromExFree(tp,tp,nil,c)>0 then
		Era.SpecialSummonFromExFree(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
