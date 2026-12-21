--パラサイト女王 (Parasite Queen)
local s,id=GetID()
local sources=LOCATION_DECK+LOCATION_GRAVE
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcMix(c,false,true,Era.IsFemale,s.levelTwo)
	local proc=Effect.CreateEffect(c)
	proc:SetType(EFFECT_TYPE_FIELD)
	proc:SetCode(EFFECT_SPSUMMON_PROC)
	proc:SetRange(LOCATION_EXTRA)
	proc:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	proc:SetCondition(function(_,fc)
		if not fc then return true end
		local tp=fc:GetControler()
		return Duel.IsExistingMatchingCard(s.fusioner,tp,LOCATION_MZONE,0,1,nil,tp,fc)
	end)
	proc:SetTarget(s.choose)
	proc:SetOperation(function(e,tp,eg,ep,ev,re,r,rp,fc)
		local g=e:GetLabelObject()
		fc:SetMaterial(g)
		Duel.Release(g,REASON_COST+REASON_MATERIAL+REASON_FUSION)
		g:DeleteGroup()
	end)
	c:RegisterEffect(proc)
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_SPSUMMON_CONDITION)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	limit:SetValue(function(e,se,sp,st)
		return not c:IsLocation(LOCATION_EXTRA) or se==proc or aux.fuslimit(e,se,sp,st)
	end)
	c:RegisterEffect(limit)
	s.inherit(c)
	local attach=Effect.CreateEffect(c)
	attach:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	attach:SetCode(EVENT_SPSUMMON_SUCCESS)
	attach:SetProperty(EFFECT_FLAG_DELAY)
	attach:SetCategory(CATEGORY_EQUIP)
	attach:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.parasite,tp,sources,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,sources)
	end)
	attach:SetOperation(s.attach)
	c:RegisterEffect(attach)
	local atk=Effect.CreateEffect(c)
	atk:SetType(EFFECT_TYPE_SINGLE)
	atk:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	atk:SetRange(LOCATION_MZONE)
	atk:SetCode(EFFECT_UPDATE_ATTACK)
	atk:SetValue(function(e)
		return 300*Duel.GetMatchingGroupCount(function(tc)
			return s.parasite(tc) and not tc:IsCode(id)
		end,e:GetHandlerPlayer(),LOCATION_ONFIELD+LOCATION_GRAVE,0,nil)
	end)
	c:RegisterEffect(atk)
	local take=Effect.CreateEffect(c)
	take:SetType(EFFECT_TYPE_QUICK_O)
	take:SetCode(EVENT_FREE_CHAIN)
	take:SetRange(LOCATION_MZONE)
	take:SetProperty(EFFECT_FLAG_CARD_TARGET)
	take:SetCategory(CATEGORY_CONTROL+CATEGORY_EQUIP)
	take:SetCountLimit(1)
	take:SetCondition(function() return c:GetEquipGroup():IsExists(s.parasite,1,nil) end)
	take:SetTarget(s.target)
	take:SetOperation(s.take)
	c:RegisterEffect(take)
end
function s.levelTwo(tc)
	return tc:IsFusionSetCard(SET_PARASITE) and tc:IsLevel(2)
end
function s.partner(tc,tp,fc,first)
	return (tc:IsControler(tp) or tc:IsFaceup()) and not tc:IsCode(id) and Era.IsFemale(tc)
		and tc:IsReleasable() and tc:IsCanBeFusionMaterial(fc,SUMMON_TYPE_SPECIAL)
		and Duel.GetLocationCountFromEx(tp,tp,Group.FromCards(first,tc),fc)>0
end
function s.fusioner(tc,tp,fc)
	return tc:IsCode(39601) and tc:IsReleasable() and tc:IsCanBeFusionMaterial(fc,SUMMON_TYPE_SPECIAL)
		and Duel.IsExistingMatchingCard(s.partner,tp,LOCATION_MZONE,LOCATION_MZONE,1,tc,tp,fc,tc)
end
function s.choose(e,tp,eg,ep,ev,re,r,rp,chk,fc)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
	local g=Duel.SelectMatchingCard(tp,s.fusioner,tp,LOCATION_MZONE,0,1,1,nil,tp,fc)
	local first=g:GetFirst()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
	g:Merge(Duel.SelectMatchingCard(tp,s.partner,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,first,tp,fc,first))
	g:KeepAlive()
	e:SetLabelObject(g)
	return true
end
function s.inherit(c)
	-- Snapshot the character before the materials change zones.
	local candidates={}
	local check=Effect.CreateEffect(c)
	check:SetType(EFFECT_TYPE_SINGLE)
	check:SetCode(EFFECT_MATERIAL_CHECK)
	check:SetValue(function()
		candidates={}
		local mats=c:GetMaterial()
		for tc in aux.Next(mats) do
			if Era.IsFemale(tc) and (mats:IsExists(s.levelTwo,1,tc) or mats:IsExists(Card.IsCode,1,tc,39601)) then
				candidates[tc]={Era.OriginCode(tc),Era.OriginOwner(tc),tc:GetCode()}
			end
		end
	end)
	c:RegisterEffect(check)
	local copy=Effect.CreateEffect(c)
	copy:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	copy:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	copy:SetCode(EVENT_SPSUMMON_SUCCESS)
	copy:SetOperation(function(_,tp)
		local choices=c:GetMaterial():Filter(function(tc) return candidates[tc]~=nil end,nil)
		if #choices==0 then return end
		local tc=choices:GetFirst()
		if #choices>1 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
			tc=choices:Select(tp,1,1,nil):GetFirst()
		end
		local data=candidates[tc]
		candidates={}
		local reset=RESET_EVENT+RESETS_STANDARD
		Era.SetOrigin(c,data[1],data[2],reset)
		local name=Effect.CreateEffect(c)
		name:SetType(EFFECT_TYPE_SINGLE)
		name:SetCode(EFFECT_ADD_CODE)
		name:SetValue(data[3])
		name:SetReset(reset)
		c:RegisterEffect(name)
	end)
	c:RegisterEffect(copy)
end
function s.parasite(tc)
	return (not tc:IsOnField() or tc:IsFaceup()) and tc:GetOriginalType()&TYPE_MONSTER~=0
		and tc:IsSetCard(SET_PARASITE)
end
function s.equip(tp,tc,host)
	if not Duel.Equip(tp,tc,host) then return end
	local limit=Effect.CreateEffect(tc)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetValue(function(_,m) return m==host end)
	limit:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(limit)
end
function s.attach(e,tp)
	local c=e:GetHandler()
	local n=math.min(3,(Duel.GetLocationCount(tp,LOCATION_SZONE)))
	if n<=0 or not c:IsFaceup() or not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local g=Duel.SelectMatchingCard(tp,s.parasite,tp,sources,0,1,n,nil)
	for tc in aux.Next(g) do s.equip(tp,tc,c) end
end
function s.victim(tc)
	return tc:IsFaceup() and tc:IsControlerCanBeChanged()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE) and s.victim(chkc) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.parasite,tp,LOCATION_SZONE,0,1,nil)
		and Duel.IsExistingTarget(s.victim,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectTarget(tp,s.victim,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_SZONE)
end
function s.take(e,tp)
	local host=Duel.GetFirstTarget()
	if not host or not host:IsFaceup() or not host:IsRelateToEffect(e) or not Duel.GetControl(host,tp) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=Duel.SelectMatchingCard(tp,s.parasite,tp,LOCATION_SZONE,0,1,1,nil):GetFirst()
	if tc then s.equip(tp,tc,host) end
end
