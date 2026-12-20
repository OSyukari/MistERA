-- Seminar Treasurer Yuuka
local s,id=c6007,6007
function s.initial_effect(c)
	Era.SeminarLink(c,id)
	local d=Era.MillenniumTrigger(c,id,s.destroy,s.target,CATEGORY_DESTROY)
	d:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_CARD_TARGET)
	local e=Effect.CreateEffect(c)
	e:SetDescription(aux.Stringid(id,1))
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e:SetProperty(EFFECT_FLAG_DELAY)
	e:SetCode(EVENT_DESTROYED)
	e:SetRange(LOCATION_MZONE+LOCATION_SZONE)
	e:SetCountLimit(1,id+100000)
	e:SetCondition(function(e,tp,eg) return eg:IsExists(s.lost,1,nil) end)
	e:SetTarget(s.settg)
	e:SetOperation(s.set)
	c:RegisterEffect(e)
end
function s.monster(c)
	return (c:IsLocation(LOCATION_MZONE) or c:IsFaceup() and (c:GetOriginalType()&TYPE_MONSTER)~=0)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and s.monster(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.monster,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,s.monster,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.destroy(e,tp)
	local c=Duel.GetFirstTarget()
	if c and c:IsRelateToEffect(e) then Duel.Destroy(c,REASON_EFFECT) end
end
function s.lost(c)
	return c:IsReason(REASON_BATTLE+REASON_EFFECT) and c:IsSetCard(Era.SET_MILLENNIUM)
		and (c:GetOriginalType()&TYPE_MONSTER)~=0 and not c:IsPreviousLocation(LOCATION_SZONE)
end
function s.spell(c)
	return c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsSetCard(Era.SET_MILLENNIUM) and c:IsSSetable()
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.spell,tp,LOCATION_DECK,0,1,nil) end
end
function s.set(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local g=Duel.SelectMatchingCard(tp,s.spell,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then Duel.SSet(tp,g) end
end
