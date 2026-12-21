local s,id,S=c39755,39755,Era.Slime
function s.initial_effect(c)
	S.icejade(c,3355732)
	local p=Effect.CreateEffect(c)
	p:SetType(EFFECT_TYPE_FIELD)
	p:SetProperty(EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_CANNOT_DISABLE)
	p:SetCode(EFFECT_SPSUMMON_PROC)
	p:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	p:SetCountLimit(1,id)
	p:SetCondition(function(e,c)
		if not c then return true end
		local tp=c:GetControler()
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil)
	end)
	c:RegisterEffect(p)
	local q=S.effect(c,1,EFFECT_TYPE_QUICK_O,LOCATION_MZONE,EVENT_FREE_CHAIN,nil,function(e,tp)
		if not S.icePlace(e,tp) then return end
		local tc=S.choose(tp,s.gendered,0,LOCATION_MZONE)
		if not tc then return end
		if Duel.GetLocationCount(tc:GetOwner(),LOCATION_SZONE)<=0 then Duel.SendtoGrave(tc,REASON_EFFECT)
		else S.place(e,tp,tc,300) end
	end)
	q:SetCondition(function() return Duel.IsMainPhase() end)
	q:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.gendered,tp,0,LOCATION_MZONE,1,nil) end
	end)
	S.iceFusion(c,{own=LOCATION_ONFIELD,opp=LOCATION_SZONE,code=59752,first=true,shuffle=true,inherit=true})
end
function s.gendered(c)
	return c:IsFaceup() and Era.Gender(c)~=ERA_GENDER_NONE
end
