-- Justice Task Force Ichika
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,s.revive,s.canRevive))
	c:RegisterEffect(tr.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.token,s.canToken,nil,s.defend))
end
function s.canRevive(e,tp)
	local g=Duel.GetFieldGroup(tp,LOCATION_MZONE,0)
	return #g>0 and not g:IsExists(function(c) return not c:IsFaceup() or Era.BACost(c)~=3 end,1,nil)
		and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK)
end
function s.revive(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK) end
end
function s.defend(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsPosition(POS_FACEUP_ATTACK) and c:IsCanChangePosition() end
	Duel.ChangePosition(c,POS_FACEUP_DEFENSE)
end
function s.mill(c)
	return c:IsSetCard(Era.SET_JUSTICETASKFORCE) and c:IsType(TYPE_MONSTER) and not c:IsCode(id) and c:IsAbleToGrave()
end
function s.canToken(e,tp)
	return Duel.IsExistingMatchingCard(s.mill,tp,LOCATION_DECK,0,1,nil) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,106010,Era.SET_JUSTICETASKFORCE,TYPE_TOKEN+TYPE_MONSTER+TYPE_NORMAL,900,900,3,RACE_FAIRY,ATTRIBUTE_LIGHT)
end
function s.token(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.mill,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT)>0 and g:GetFirst():IsLocation(LOCATION_GRAVE)
		and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(Duel.CreateToken(tp,106010),0,tp,tp,false,false,POS_FACEUP)
	end
end
