local s,id,S=c39751,39751,Era.Slime
function s.initial_effect(c)
	local opts={own=LOCATION_HAND+LOCATION_ONFIELD,first=true}
	local e=S.effect(c,0,EFFECT_TYPE_IGNITION,LOCATION_HAND+LOCATION_MZONE,nil,CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON,function(e,tp)
		S.fuse(e,tp,opts)
	end)
	e:SetTarget(S.fusionTarget(opts))
	local m=S.effect(c,1,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,EVENT_BE_MATERIAL,nil,function(e,tp)
		S.fromGY(e,tp,200)
	end,"unlimited")
	m:SetProperty(EFFECT_FLAG_DELAY)
	m:SetCondition(function(e,tp,eg,ep,ev,re,r,rp) return r&REASON_FUSION~=0 end)
	m:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return S.hasGY(tp) end
	end)
end
