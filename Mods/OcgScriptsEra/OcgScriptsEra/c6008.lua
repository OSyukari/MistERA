-- Seminar President "Big Sister" Rio
local s,id=c6008,6008
function s.initial_effect(c)
	Era.SeminarLink(c,id)
	Era.MillenniumTrigger(c,id,s.destroy,s.target,CATEGORY_DESTROY)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,1))
	e:SetType(EFFECT_TYPE_QUICK_O)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCountLimit(1,id+100000)
	e:SetTarget(s.sptg)
	e:SetOperation(s.summon)
	c:RegisterEffect(e)
end
function s.backrow(c)
	return c:GetSequence()<5
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Duel.GetMatchingGroup(s.backrow,tp,0,LOCATION_SZONE,nil)
	if chk==0 then return #g>0 end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,#g,0,0)
end
function s.destroy(e,tp)
	Duel.Destroy(Duel.GetMatchingGroup(s.backrow,tp,0,LOCATION_SZONE,nil),REASON_EFFECT)
end
function s.filter(c,e,tp)
	return s.backrow(c) and c:IsFaceup() and (c:GetOriginalType()&TYPE_MONSTER)~=0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.other(c,tp)
	return c:IsFaceup() and c:IsCanBePlacedOnField(tp)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_SZONE) and s.filter(chkc,e,tp) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.other,tp,LOCATION_MZONE,0,1,nil,tp)
		and Duel.IsExistingTarget(s.filter,tp,LOCATION_SZONE,0,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectTarget(tp,s.filter,tp,LOCATION_SZONE,0,1,1,nil,e,tp)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,tp,LOCATION_SZONE)
end
function s.summon(e,tp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)==0 then return end
	Era.BASetCost(tc,math.max(1,Era.BACost(tc)-1))
	Era.MillenniumSelectPlace(e,tp,LOCATION_MZONE,s.other,tc)
end
