local s,id,T=c99703,99703,Era.Tentacle
function s.initial_effect(c)
	T.trap(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_ATTACK_ANNOUNCE)
	e:SetCondition(T.deployed)
	e:SetCountLimit(2,id+EFFECT_COUNT_CODE_OATH)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk) if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 end end)
	e:SetOperation(s.cover)
	c:RegisterEffect(e)
end
function s.cover(e,tp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local vine=Duel.CreateToken(tp,199700)
	if Duel.SpecialSummon(vine,0,tp,tp,false,false,POS_FACEUP_ATTACK)>0 and a and a:IsLocation(LOCATION_MZONE) then
		Duel.ChangeAttackTarget(vine)
		local roll=Duel.TossDice(tp,1)
		if roll<=2 then
			Era.Trigger(c,"fallen_vine",a,100,vine)
		elseif roll<=4 then
			T.apply(c,a,EFFECT_UPDATE_ATTACK,-math.floor(a:GetAttack()/2))
			Era.Trigger(c,"brush",a,100,vine)
		else
			T.apply(c,a,EFFECT_DISABLE)
			T.apply(c,a,EFFECT_DISABLE_EFFECT)
			Era.Trigger(c,"spray",a,100,vine)
		end
	end
	if c:IsRelateToEffect(e) then s.recover(c,tp) end
end
function s.recover(c,tp)
	if Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)<2 then return end
	-- The core rejects IsAbleToHand while a Normal Trap is marked to leave the field.
	c:CancelToGrave()
	if c:IsAbleToHand() and Duel.SelectYesNo(tp,aux.Stringid(id,1)) and Duel.SendtoHand(c,nil,REASON_EFFECT)>0 then return end
	c:CancelToGrave(false)
end
