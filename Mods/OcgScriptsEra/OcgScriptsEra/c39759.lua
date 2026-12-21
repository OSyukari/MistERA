local s,id,S=c39759,39759,Era.Slime
function s.initial_effect(c)
	S.icejade(c,55151012)
	local opts={own=LOCATION_HAND+LOCATION_ONFIELD,code=59750}
	local e=S.effect(c,0,EFFECT_TYPE_IGNITION,LOCATION_HAND+LOCATION_MZONE,nil,CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON,function(e,tp)
		if S.icePlace(e,tp) then S.fuse(e,tp,opts) end
	end)
	e:SetTarget(S.fusionTarget(opts))
end
