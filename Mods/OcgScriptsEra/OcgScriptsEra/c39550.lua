-- Anusphere - Tenta Tail
local s,id=c39550,39550
function s.initial_effect(c)
	c:SetUniqueOnField(1,1,id,LOCATION_ONFIELD)
	local fit=Effect.CreateEffect(c)
	fit:SetType(EFFECT_TYPE_IGNITION)
	fit:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	fit:SetCategory(CATEGORY_EQUIP+CATEGORY_SPECIAL_SUMMON)
	fit:SetTarget(s.fittg)
	fit:SetOperation(s.fit)
	c:RegisterEffect(fit)
	for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
			EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
		local lock=Effect.CreateEffect(c)
		lock:SetType(EFFECT_TYPE_EQUIP)
		lock:SetCode(code)
		lock:SetCondition(s.locked)
		lock:SetValue(1)
		c:RegisterEffect(lock)
	end
	local release=Effect.CreateEffect(c)
	release:SetType(EFFECT_TYPE_IGNITION)
	release:SetRange(LOCATION_SZONE)
	release:SetCountLimit(1,id)
	release:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_ATKCHANGE)
	release:SetTarget(s.releasetg)
	release:SetOperation(s.release)
	c:RegisterEffect(release)
end
function s.locked(e)
	local tc=e:GetHandler():GetEquipTarget()
	return tc and not tc:IsSetCard(SET_GUSTO)
		and Era.Get("sensitivity_a",Era.OriginOwner(tc),Era.OriginCode(tc))<3
end
function s.host(tc)
	return tc:IsFaceup() and Era.IsGendered(tc)
end
function s.revive(tc,e,tp)
	return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)
		and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK)
end
function s.fittg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local hasHost=Duel.IsExistingMatchingCard(s.host,tp,LOCATION_MZONE,0,1,nil)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and c:CheckUniqueOnField(tp)
		and (hasHost or Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.revive,tp,LOCATION_GRAVE,0,1,c,e,tp)) end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,c,1,tp,c:GetLocation())
	if not hasHost then Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE) end
end
function s.fit(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:CheckUniqueOnField(tp)
		or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local tc
	if Duel.IsExistingMatchingCard(s.host,tp,LOCATION_MZONE,0,1,nil) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
		tc=Duel.SelectMatchingCard(tp,s.host,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	else
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		tc=Duel.SelectMatchingCard(tp,s.revive,tp,LOCATION_GRAVE,0,1,1,c,e,tp):GetFirst()
		if not tc or Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP_ATTACK)==0 then return end
	end
	if tc and Duel.Equip(tp,c,tc) then
		local limit=Effect.CreateEffect(c)
		limit:SetType(EFFECT_TYPE_SINGLE)
		limit:SetCode(EFFECT_EQUIP_LIMIT)
		limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		limit:SetReset(RESET_EVENT+RESETS_STANDARD)
		limit:SetValue(function(_,host) return host==tc end)
		c:RegisterEffect(limit)
		-- JP 39550 L211 / NEGUSTAR_COM.ERB L2971-2996: pass frame=2 (skipClosing) when Gusto or sensitivity_a >= 3 exempts the host from the material-lock debuff message.
		local exempt=tc:IsSetCard(SET_GUSTO)
			or Era.Get("sensitivity_a",Era.OriginOwner(tc),Era.OriginCode(tc))>=3
		Era.Trigger(c,"tail_fit",tc,300,tc,nil,exempt and 2 or 0)
	end
end
function s.releasetg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:GetEquipTarget()~=nil and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_SZONE)
end
function s.release(e,tp)
	local c=e:GetHandler()
	local tc=c:GetEquipTarget()
	if not tc or not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0
		or not c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK) then return end
	local level=tc:GetLevel()
	Era.Trigger(c,"tail_release",tc,300,tc)
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetCode(EFFECT_SET_ATTACK_FINAL)
	atk:SetValue(0)
	atk:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(atk)
	if Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK)>0 and level>0 then
		local lv=atk:Clone()
		lv:SetCode(EFFECT_CHANGE_LEVEL)
		lv:SetValue(level)
		c:RegisterEffect(lv)
	end
end
