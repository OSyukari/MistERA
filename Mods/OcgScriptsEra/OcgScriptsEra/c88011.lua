local s,id=GetID()
local X=Era.Eyes
function s.initial_effect(c)
	X.trap(c)
	local e=X.effect(c,EFFECT_TYPE_ACTIVATE,nil,EVENT_ATTACK_ANNOUNCE,nil,function(e,tp)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) then return end
		Duel.NegateAttack()
		X.scene(c,"intercept",tc)
		if tc:IsType(TYPE_EFFECT) then X.attach(tp,tc,X.pick(tp,X.face,LOCATION_MZONE,0,HINTMSG_EQUIP,88005),true) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		local a=Duel.GetAttacker()
		if chkc then return chkc==a end
		if chk==0 then return a and a:IsControler(1-tp) and Era.IsFemale(a) and a:IsCanBeEffectTarget(e)
			and X.has(tp,88008,LOCATION_SZONE) and X.has(tp,88005) end
		Duel.SetTargetCard(a)
	end)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
end
