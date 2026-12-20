-- Noblesse oblige
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.fuse,s.canFuse))
	local e=tr.effect(c,2,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EFFECT_DESTROY_REPLACE,LOCATION_GRAVE,s.replace)
	e:SetTarget(s.target)
	e:SetValue(function(e,tc) return s.protect(tc,e:GetHandlerPlayer()) end)
	c:RegisterEffect(e)
end
function s.canFuse(e,tp)
	local g=tr.fusionOptions(e,tp,LOCATION_HAND)
	return #g>0
end
function s.benedictio(c) return c:IsCode(65910) and c:IsSSetable() end
function s.fuse(e,tp)
	if tr.fuse(e,tp,LOCATION_HAND) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.benedictio,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
		Duel.SSet(tp,Duel.SelectMatchingCard(tp,s.benedictio,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil))
	end
end
function s.protect(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsOnField() and c:GetOriginalType()&TYPE_MONSTER~=0
		and c:IsSetCard(Era.SET_TEAPARTY) and c:IsReason(REASON_BATTLE+REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToRemove() and eg:IsExists(s.protect,1,nil,tp) end
	return Duel.SelectEffectYesNo(tp,e:GetHandler(),96)
end
function s.replace(e,tp) Duel.Remove(e:GetHandler(),POS_FACEUP,REASON_EFFECT+REASON_REPLACE) end
