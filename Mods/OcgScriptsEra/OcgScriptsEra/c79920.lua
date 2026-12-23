--触手服.alc
local s,id=GetID()
function s.initial_effect(c)
	local eq=Effect.CreateEffect(c)
	eq:SetCategory(CATEGORY_EQUIP)
	eq:SetType(EFFECT_TYPE_ACTIVATE)
	eq:SetCode(EVENT_FREE_CHAIN)
	eq:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_CONTINUOUS_TARGET)
	eq:SetTarget(s.target)
	eq:SetOperation(s.equip)
	c:RegisterEffect(eq)
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetValue(function(_,tc) return s.female(tc) end)
	c:RegisterEffect(limit)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCode(EVENT_CHAIN_SOLVED)
	e1:SetCondition(function(e,tp,eg,ep,ev,re,r,rp) return rp==1-tp and e:GetHandler():GetEquipTarget()~=nil end)
	e1:SetOperation(s.adjust)
	c:RegisterEffect(e1)
	local e2=eq:Clone()
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.condition)
	c:RegisterEffect(e2)
end
function s.female(c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.affinity(c)
	return c:IsFaceup() and (c:IsSetCard(SET_DOT_ALC) or c:IsSetCard(SET_TENTACLE))
end
function s.condition(e,tp,eg)
	return eg:IsExists(function(tc) return tc:GetSummonPlayer()==1-tp end,1,nil)
		and Duel.IsExistingMatchingCard(s.affinity,tp,LOCATION_MZONE,0,1,nil)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and s.female(chkc) end
	if chk==0 then return (e:IsHasType(EFFECT_TYPE_ACTIVATE) or Duel.GetLocationCount(tp,LOCATION_SZONE)>0)
		and Duel.IsExistingTarget(s.female,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,s.female,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function s.equip(e,tp)
	local c,tc=e:GetHandler(),Duel.GetFirstTarget()
	local grave=c:IsLocation(LOCATION_GRAVE)
	if not c:IsRelateToEffect(e) or not tc or not tc:IsRelateToEffect(e) or not s.female(tc)
		or (grave and Duel.GetLocationCount(tp,LOCATION_SZONE)<=0) or not Duel.Equip(tp,c,tc) then return end
	if s.affinity(tc) then
		Era.Trigger(c,"suit_display",tc,grave and 100 or 50)
	else
		-- JP 79920 L184-192 (hand/SZone) & L286-294 (GY): unify sequential 全身愛撫(50) -> 晒しもの(150) into one trigger per distinct opening.
		Era.Trigger(c,grave and "suit_equip_grave" or "suit_equip",tc,150)
	end
end
function s.adjust(e,tp)
	local c=e:GetHandler()
	local tc=c:GetEquipTarget()
	if not tc or not tc:IsFaceup() or tc:IsImmuneToEffect(e) then return end
	local boost=s.affinity(tc)
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetCode(EFFECT_UPDATE_ATTACK)
	atk:SetValue(boost and 500 or -500)
	atk:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(atk)
	if not boost then Era.Trigger(c,"suit_caress",tc,50) end
	if tc:GetAttack()<=0 and Era.PlaceSeedbed(tc,tp,tc:GetOwner()) then
		Era.Trigger(c,"suit_seedbed",tc,500)
	end
end
