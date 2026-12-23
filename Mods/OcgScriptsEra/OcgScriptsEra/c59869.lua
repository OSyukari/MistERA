-- E.Ɽꓤ.A GⱤꓤendios. Fall Stride uses the printed overlay procedure.
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	c:EnableReviveLimit()
	local limit=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_SPSUMMON_CONDITION)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	limit:SetValue(aux.FALSE)
	c:RegisterEffect(limit)
	local stride=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_EXTRA,0,id)
	stride:SetCategory(CATEGORY_SPECIAL_SUMMON)
	stride:SetCondition(function(e,tp)
		return Duel.GetTurnCount()>2 and Duel.GetTurnPlayer()==tp and Duel.IsMainPhase()
	end)
	stride:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.count(tp,R.ready)>=4 end
		R.lock(c,tp,4,4,true)
	end)
	stride:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.material,tp,LOCATION_MZONE,0,1,nil,tp,c)
			and c:IsCanBeSpecialSummoned(e,0,tp,true,true,POS_FACEUP,tp,0xff) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_EXTRA)
	end)
	stride:SetOperation(s.stride)
	c:RegisterEffect(stride)
	R.avatar(c,s.other)
	local f=R.effect(c,EFFECT_TYPE_FIELD,EFFECT_IMMUNE_EFFECT,LOCATION_MZONE)
	f:SetTargetRange(LOCATION_MZONE,0)
	f:SetTarget(function(e,tc) return tc~=c and s.other(tc) end)
	f:SetValue(function(e,te) return te:GetOwner()~=c end)
	c:RegisterEffect(f)
	local a=f:Clone()
	a:SetCode(EFFECT_UPDATE_ATTACK)
	a:SetValue(1000)
	c:RegisterEffect(a)
	local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,2,id+100000)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.canBind(e,tp,true) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
	end)
	e:SetOperation(function(e,tp) R.bind(e,tp,true) end)
	c:RegisterEffect(e)
end
function s.other(c) return c:IsFaceup() and c:IsType(TYPE_HYPERDIMENSION) and R.rogue(c) end
function s.material(c,tp,sc)
	return R.master(c) and c:IsCanOverlay() and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function s.stride(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not Duel.IsExistingMatchingCard(s.material,tp,LOCATION_MZONE,0,1,nil,tp,c) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local g=Duel.SelectMatchingCard(tp,s.material,tp,LOCATION_MZONE,0,1,1,nil,tp,c)
	local tc=g:GetFirst()
	if not tc or tc:IsImmuneToEffect(e) then return end
	local bound=Duel.GetMatchingGroup(R.bound,tp,LOCATION_SZONE,0,nil)
	local total=#bound
	local idx=0
	-- Fan-out stride trigger: 0 = single (open+close), 1 = first (open only), 2 = middle (AP only), 3 = last (close only).
	for host in aux.Next(bound) do
		idx=idx+1
		local flag=total<=1 and 0 or (idx==1 and 1 or (idx==total and 3 or 2))
		Era.Trigger(c,"stride",host,flag)
	end
	local mats=tc:GetOverlayGroup()
	if #mats>0 then Duel.Overlay(c,mats) end
	c:SetMaterial(g)
	Duel.Overlay(c,g)
	if Duel.SpecialSummon(c,0,tp,tp,true,true,POS_FACEUP)>0 then c:CompleteProcedure() end
end
